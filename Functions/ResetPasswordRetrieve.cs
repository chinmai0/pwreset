using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using VoiceReset.Functions.Data;
using VoiceReset.Functions.Models;
using VoiceReset.Functions.Security;

namespace VoiceReset.Functions.Functions;

public sealed class ResetPasswordRetrieve
{
    private readonly ILogger<ResetPasswordRetrieve> _log;
    private readonly IResetsStore _resets;
    private readonly IPasswordEncryptor _encryptor;
    private readonly JsonSerializerOptions _json;

    public ResetPasswordRetrieve(
        ILogger<ResetPasswordRetrieve> log,
        IResetsStore resets,
        IPasswordEncryptor encryptor)
    {
        _log = log;
        _resets = resets;
        _encryptor = encryptor;
        _json = new(JsonSerializerDefaults.Web);
    }

    public sealed record PasswordDto(string password);

    [Function("ResetPasswordRetrieve")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "reset/{id}/password")]
        HttpRequestData req,
        string id,
        FunctionContext ctx)
    {
        if (string.IsNullOrWhiteSpace(id))
            return await BadRequest(req, "id is required");

        // Cross-partition lookup by id
        var doc = await _resets.GetByIdAsync(id, ctx.CancellationToken);
        if (doc is null)
            return await NotFound(req, "Request not found");

        // Check if password has been generated
        if (string.IsNullOrWhiteSpace(doc.GeneratedPasswordHash))
            return await BadRequest(req, "No password available for this request");

        // Check if password retrieval has expired
        if (doc.PasswordRetrievalExpiresAtUtc.HasValue && 
            DateTime.UtcNow > doc.PasswordRetrievalExpiresAtUtc.Value)
        {
            _log.LogWarning("password_retrieval_expired {RequestId}", id);
            return await Gone(req, "Password retrieval link has expired");
        }

        // Check if password has already been retrieved
        if (doc.PasswordRetrievedAtUtc.HasValue)
        {
            _log.LogWarning("password_already_retrieved {RequestId} {PreviousRetrievalTime}", 
                id, doc.PasswordRetrievedAtUtc.Value);
            return await Gone(req, "Password has already been retrieved");
        }

        // Decrypt the password
        string plainPassword;
        try
        {
            plainPassword = _encryptor.Decrypt(doc.GeneratedPasswordHash);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "password_decryption_failed {RequestId}", id);
            return await ServerError(req, "Failed to decrypt password");
        }
        
        // Mark as retrieved FIRST (before returning) to prevent race conditions
        var now = DateTime.UtcNow;
        var clientIp = GetClientIp(req);
        
        doc.PasswordRetrievedAtUtc = now;
        doc.PasswordRetrievedFromIp = clientIp;
        doc.Status = Models.ResetStatus.Completed;  // Mark as completed to prevent reuse
        doc.Audit.Add(new AuditEntry 
        { 
            TsUtc = now, 
            Who = clientIp ?? "unknown", 
            What = "password_retrieved_completed" 
        });

        await _resets.ReplaceAsync(doc, ctx.CancellationToken);

        _log.LogInformation("password_retrieved {RequestId} {ClientIp}", id, clientIp);

        // Return the decrypted password with security headers
        var response = req.CreateResponse(HttpStatusCode.OK);
        response.Headers.Add("Cache-Control", "no-store, no-cache, must-revalidate, private");
        response.Headers.Add("Pragma", "no-cache");
        response.Headers.Add("X-Content-Type-Options", "nosniff");
        
        var passwordDto = new PasswordDto(plainPassword);
        await response.WriteAsJsonAsync(passwordDto, ctx.CancellationToken);

        return response;
    }

    private static string? GetClientIp(HttpRequestData req)
    {
        if (req.Headers.TryGetValues("X-Forwarded-For", out var values))
            return values.FirstOrDefault()?.Split(',')[0].Trim();
        if (req.Headers.TryGetValues("X-Real-IP", out var realIp))
            return realIp.FirstOrDefault();
        return null;
    }

    private static async Task<HttpResponseData> BadRequest(HttpRequestData req, string msg)
    {
        var r = req.CreateResponse(HttpStatusCode.BadRequest);
        r.Headers.Add("Content-Type", "application/json");
        await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}");
        return r;
    }

    private static async Task<HttpResponseData> NotFound(HttpRequestData req, string msg)
    {
        var r = req.CreateResponse(HttpStatusCode.NotFound);
        r.Headers.Add("Content-Type", "application/json");
        await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}");
        return r;
    }

    private static async Task<HttpResponseData> Gone(HttpRequestData req, string msg)
    {
        var r = req.CreateResponse(HttpStatusCode.Gone);
        r.Headers.Add("Content-Type", "application/json");
        await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}");
        return r;
    }

    private static async Task<HttpResponseData> ServerError(HttpRequestData req, string msg)
    {
        var r = req.CreateResponse(HttpStatusCode.InternalServerError);
        r.Headers.Add("Content-Type", "application/json");
        await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}");
        return r;
    }
}


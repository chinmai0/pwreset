using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using VoiceReset.Functions.Data;
using VoiceReset.Functions.Models;
using VoiceReset.Functions.Security;
using ResetState = VoiceReset.Functions.Models.ResetStatus;

namespace VoiceReset.Functions.Functions;

public sealed class ResetApprove
{
    private readonly ILogger<ResetApprove> _log;
    private readonly IResetsStore _resets;
    private readonly ITokenHasher _hasher;
    private readonly JsonSerializerOptions _json;

    public ResetApprove(ILogger<ResetApprove> log, IResetsStore resets, ITokenHasher hasher)
    {
        _log = log;
        _resets = resets;
        _hasher = hasher;
        _json = new(JsonSerializerDefaults.Web);
    }

    public sealed record ApproveDto(string? id, string? token);
    public sealed record ResponseDto(string id, string status);

    [Function("ResetApprove")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "reset/approve")]
        HttpRequestData req,
        FunctionContext ctx)
    {
        ApproveDto? body;
        try
        {
            using var stream = req.Body;
            body = await JsonSerializer.DeserializeAsync<ApproveDto>(stream, _json, ctx.CancellationToken);
        }
        catch
        {
            return await BadRequest(req, "Invalid JSON");
        }

        if (string.IsNullOrWhiteSpace(body?.id) || string.IsNullOrWhiteSpace(body?.token))
            return await BadRequest(req, "id and token are required");

        var id = body!.id!.Trim();
        var token = body!.token!.Trim();

        // Find the request by id (cross-partition)
        var doc = await _resets.GetByIdAsync(id, ctx.CancellationToken);
        if (doc is null)
            return await NotFound(req, $"Request '{id}' not found");

        if (doc.Status != ResetState.PendingApproval)
            return await Conflict(req, $"Request is {doc.Status}, cannot approve");

        // Expiry check
        if (DateTime.UtcNow > doc.TokenExpiresAtUtc)
        {
            doc.Status = ResetState.Expired;
            doc.Audit.Add(new AuditEntry { TsUtc = DateTime.UtcNow, Who = "system", What = "token_expired" });
            await _resets.ReplaceAsync(doc, ctx.CancellationToken);
            return await Conflict(req, "Token expired");
        }

        // Token verification
        if (!_hasher.Verify(token, doc.TokenHash))
            return await Unauthorized(req, "Invalid token");

        // Update status + approval info
        var now = DateTime.UtcNow;
        doc.Status = ResetState.Approved;
        doc.Approval.ApprovedAtUtc = now;
        doc.Approval.ApproverIp = GetClientIp(req);
        doc.Audit.Add(new AuditEntry { TsUtc = now, Who = "supervisor", What = "approved" });

        await _resets.ReplaceAsync(doc, ctx.CancellationToken);

        _log.LogInformation("reset_request_approved {Id} {UserEmail}", doc.Id, doc.UserEmail);

        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteAsJsonAsync(new ResponseDto(doc.Id, "Approved"), ctx.CancellationToken);
        return res;
    }

    private static string? GetClientIp(HttpRequestData req)
    {
        if (req.Headers.TryGetValues("X-Forwarded-For", out var v))
            return v.FirstOrDefault()?.Split(',')[0].Trim();
        return null;
    }

    private static async Task<HttpResponseData> BadRequest(HttpRequestData req, string msg)
    { var r = req.CreateResponse(HttpStatusCode.BadRequest); r.Headers.Add("Content-Type", "application/json"); await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); return r; }

    private static async Task<HttpResponseData> NotFound(HttpRequestData req, string msg)
    { var r = req.CreateResponse(HttpStatusCode.NotFound); r.Headers.Add("Content-Type", "application/json"); await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); return r; }

    private static async Task<HttpResponseData> Conflict(HttpRequestData req, string msg)
    { var r = req.CreateResponse(HttpStatusCode.Conflict); r.Headers.Add("Content-Type", "application/json"); await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); return r; }

    private static async Task<HttpResponseData> Unauthorized(HttpRequestData req, string msg)
    { var r = req.CreateResponse(HttpStatusCode.Unauthorized); r.Headers.Add("Content-Type", "application/json"); await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); return r; }
}

using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using VoiceReset.Functions.Data;
using VoiceReset.Functions.Models;
using ResetState = VoiceReset.Functions.Models.ResetStatus;

namespace VoiceReset.Functions.Functions;

/// <summary>
/// Development-only endpoint to manually approve a pending request for testing.
/// Only available when AZURE_FUNCTIONS_ENVIRONMENT=Development and BYPASS_SUPERVISOR_APPROVAL=true
/// </summary>
public sealed class DevApprovalBypass
{
    private readonly ILogger<DevApprovalBypass> _log;
    private readonly IResetsStore _resets;
    private readonly IConfiguration _cfg;
    private readonly JsonSerializerOptions _json;
    private readonly bool _isDev;
    private readonly bool _bypassEnabled;

    public DevApprovalBypass(
        ILogger<DevApprovalBypass> log,
        IResetsStore resets,
        IConfiguration cfg)
    {
        _log = log;
        _resets = resets;
        _cfg = cfg;
        _json = new(JsonSerializerDefaults.Web);
        _isDev = string.Equals(cfg["AZURE_FUNCTIONS_ENVIRONMENT"], "Development", StringComparison.OrdinalIgnoreCase);
        _bypassEnabled = string.Equals(cfg["BYPASS_SUPERVISOR_APPROVAL"], "true", StringComparison.OrdinalIgnoreCase);
    }

    public sealed record ApproveRequestDto(string requestId, string userEmail);
    public sealed record ApprovalResponseDto(string id, string status, string message);

    [Function("DevApprovalBypass")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "dev/approve")] HttpRequestData req,
        FunctionContext ctx)
    {
        // Only allow in development with bypass enabled
        if (!_isDev || !_bypassEnabled)
        {
            var forbidden = req.CreateResponse(HttpStatusCode.Forbidden);
            forbidden.Headers.Add("Content-Type", "application/json");
            await forbidden.WriteStringAsync("{\"error\":\"This endpoint is only available in development mode with bypass enabled\"}");
            return forbidden;
        }

        ApproveRequestDto? body;
        try
        {
            using var stream = req.Body;
            body = await JsonSerializer.DeserializeAsync<ApproveRequestDto>(stream, _json, ctx.CancellationToken);
        }
        catch
        {
            return await BadRequest(req, "Invalid JSON");
        }

        if (string.IsNullOrWhiteSpace(body?.requestId))
            return await BadRequest(req, "requestId is required");

        if (string.IsNullOrWhiteSpace(body?.userEmail))
            return await BadRequest(req, "userEmail is required");

        var id = body.requestId.Trim();
        var email = body.userEmail.Trim();

        // Try to find in pending container first
        var doc = await _resets.GetPendingByIdAsync(id, email, ctx.CancellationToken);
        
        if (doc is null)
        {
            // Try main container with cross-partition query
            doc = await _resets.GetByIdAsync(id, ctx.CancellationToken);
            
            if (doc is null)
                return await NotFound(req, $"Request '{id}' not found");
        }

        if (doc.Status != ResetState.PendingApproval)
            return await Conflict(req, $"Request is already {doc.Status}, cannot approve");

        // Check if approval token has expired
        var now = DateTime.UtcNow;
        if (now > doc.TokenExpiresAtUtc)
        {
            _log.LogWarning("Approval token expired for {RequestId}, marking as expired", doc.Id);
            doc.Status = ResetState.Expired;
            doc.Audit.Add(new AuditEntry { TsUtc = now, Who = "system", What = "approval_token_expired" });
            
            // Update in the appropriate container
            if (string.IsNullOrWhiteSpace(doc.ServiceNowTicketNumber))
                await _resets.ReplacePendingAsync(doc, ctx.CancellationToken);
            else
                await _resets.ReplaceAsync(doc, ctx.CancellationToken);
                
            return await Conflict(req, "Request has expired. Please submit a new request.");
        }
        doc.Status = ResetState.Approved;
        doc.Approval.ApprovedAtUtc = now;
        doc.Approval.ApproverIp = GetClientIp(req) ?? "dev-bypass";
        doc.Audit.Add(new AuditEntry 
        { 
            TsUtc = now, 
            Who = "dev-bypass", 
            What = "manually_approved_via_dev_endpoint" 
        });

        // Update in the appropriate container
        if (string.IsNullOrWhiteSpace(doc.ServiceNowTicketNumber))
        {
            // Still in pending container
            await _resets.ReplacePendingAsync(doc, ctx.CancellationToken);
        }
        else
        {
            // Already in main container
            await _resets.ReplaceAsync(doc, ctx.CancellationToken);
        }

        _log.LogInformation("dev_approval_bypass {Id} {UserEmail}", doc.Id, doc.UserEmail);

        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteAsJsonAsync(
            new ApprovalResponseDto(doc.Id, doc.Status.ToString(), "Request approved via dev bypass"),
            ctx.CancellationToken);
        return res;
    }

    private static string? GetClientIp(HttpRequestData req)
    {
        if (req.Headers.TryGetValues("X-Forwarded-For", out var v))
            return v.FirstOrDefault()?.Split(',')[0].Trim();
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

    private static async Task<HttpResponseData> Conflict(HttpRequestData req, string msg)
    { 
        var r = req.CreateResponse(HttpStatusCode.Conflict); 
        r.Headers.Add("Content-Type", "application/json"); 
        await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); 
        return r; 
    }
}


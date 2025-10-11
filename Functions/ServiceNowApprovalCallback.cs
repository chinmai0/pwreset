using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using VoiceReset.Functions.Data;
using VoiceReset.Functions.Models;
using ResetState = VoiceReset.Functions.Models.ResetStatus;

namespace VoiceReset.Functions.Functions;

public sealed class ServiceNowApprovalCallback
{
    private readonly ILogger<ServiceNowApprovalCallback> _log;
    private readonly IResetsStore _resets;
    private readonly JsonSerializerOptions _json;

    public ServiceNowApprovalCallback(ILogger<ServiceNowApprovalCallback> log, IResetsStore resets)
    {
        _log = log;
        _resets = resets;
        _json = new(JsonSerializerDefaults.Web);
    }

    public sealed record ServiceNowApprovalDto(string? requestId, bool approved = true, string? approverEmail = null);
    public sealed record ResponseDto(string id, string status);

    [Function("ServiceNowApprovalCallback")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "servicenow/approval")] HttpRequestData req,
        FunctionContext ctx)
    {
        ServiceNowApprovalDto? body;
        try
        {
            using var stream = req.Body;
            body = await JsonSerializer.DeserializeAsync<ServiceNowApprovalDto>(stream, _json, ctx.CancellationToken);
        }
        catch
        {
            return await BadRequest(req, "Invalid JSON");
        }

        if (string.IsNullOrWhiteSpace(body?.requestId))
            return await BadRequest(req, "requestId is required");

        var id = body.requestId!.Trim();
        
        // Try to find in main container first (cross-partition query)
        var doc = await _resets.GetByIdAsync(id, ctx.CancellationToken);
        
        // If not found in main, the request might still be in pending container
        // (This can happen if ticket number wasn't captured during creation)
        // Since we need to search pending by partition key, we need the user email
        // For now, we'll rely on the cross-partition query finding it in main container
        // after it's been moved. If it's truly in pending, this approval should fail
        // until the document is moved to main with the ticket number.
        
        if (doc is null)
            return await NotFound(req, $"Request '{id}' not found in main container");

        if (doc.Status != ResetState.PendingApproval)
            return await Conflict(req, $"Request is {doc.Status}, cannot approve");

        // Check if approval token has expired
        var now = DateTime.UtcNow;
        if (now > doc.TokenExpiresAtUtc)
        {
            _log.LogWarning("Approval token expired for {RequestId}, marking as expired", doc.Id);
            doc.Status = ResetState.Expired;
            doc.Audit.Add(new AuditEntry { TsUtc = now, Who = "system", What = "approval_token_expired" });
            await _resets.ReplaceAsync(doc, ctx.CancellationToken);
            return await Conflict(req, "Request has expired. Please submit a new request.");
        }

        // Handle rejection path from ServiceNow
        if (!body.approved)
        {
            doc.Status = ResetState.Rejected;
            doc.Approval.ApproverIp = GetClientIp(req) ?? "servicenow";
            doc.Audit.Add(new AuditEntry { TsUtc = now, Who = body.approverEmail ?? "servicenow", What = "rejected_in_servicenow" });

            await _resets.ReplaceAsync(doc, ctx.CancellationToken);

            _log.LogInformation("servicenow_rejection_applied {Id} {UserEmail}", doc.Id, doc.UserEmail);

            var rej = req.CreateResponse(HttpStatusCode.OK);
            await rej.WriteAsJsonAsync(new ResponseDto(doc.Id, doc.Status.ToString()), ctx.CancellationToken);
            return rej;
        }

        // Otherwise, apply approval
        doc.Status = ResetState.Approved;
        doc.Approval.ApprovedAtUtc = now;
        doc.Approval.ApproverIp = GetClientIp(req) ?? "servicenow";
        doc.Audit.Add(new AuditEntry { TsUtc = now, Who = body.approverEmail ?? "servicenow", What = "approved_in_servicenow" });

        await _resets.ReplaceAsync(doc, ctx.CancellationToken);

        _log.LogInformation("servicenow_approval_applied {Id} {UserEmail}", doc.Id, doc.UserEmail);

        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteAsJsonAsync(new ResponseDto(doc.Id, doc.Status.ToString()), ctx.CancellationToken);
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
    { var r = req.CreateResponse(HttpStatusCode.BadRequest); r.Headers.Add("Content-Type", "application/json"); await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); return r; }
    private static async Task<HttpResponseData> NotFound(HttpRequestData req, string msg)
    { var r = req.CreateResponse(HttpStatusCode.NotFound); r.Headers.Add("Content-Type", "application/json"); await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); return r; }
    private static async Task<HttpResponseData> Conflict(HttpRequestData req, string msg)
    { var r = req.CreateResponse(HttpStatusCode.Conflict); r.Headers.Add("Content-Type", "application/json"); await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); return r; }
}



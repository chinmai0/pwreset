using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using VoiceReset.Functions.Data;
using VoiceReset.Functions.Models;
using ResetState = VoiceReset.Functions.Models.ResetStatus;

namespace VoiceReset.Functions.Functions;

public sealed class ResetComplete
{
    private readonly ILogger<ResetComplete> _log;
    private readonly IResetsStore _resets;
    private readonly JsonSerializerOptions _json;

    public ResetComplete(ILogger<ResetComplete> log, IResetsStore resets)
    {
        _log = log;
        _resets = resets;
        _json = new(JsonSerializerDefaults.Web);
    }

    public sealed record CompleteDto(string? id);
    public sealed record ResponseDto(string id, string status);

    [Function("ResetComplete")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "reset/complete")]
        HttpRequestData req,
        FunctionContext ctx)
    {
        CompleteDto? body;
        try
        {
            using var s = req.Body;
            body = await JsonSerializer.DeserializeAsync<CompleteDto>(s, _json, ctx.CancellationToken);
        }
        catch { return await BadRequest(req, "Invalid JSON"); }

        if (string.IsNullOrWhiteSpace(body?.id))
            return await BadRequest(req, "id is required");

        // Cross-partition lookup by id
        var doc = await _resets.GetByIdAsync(body!.id!, ctx.CancellationToken);
        if (doc is null)
            return await NotFound(req, $"Request '{body.id}' not found");

        if (doc.Status != ResetState.Approved)
            return await Conflict(req, $"Request is {doc.Status}, cannot complete");

        // --- Mock the actual reset here (v0.1)
        var now = DateTime.UtcNow;
        doc.Status = ResetState.Completed;
        doc.Audit.Add(new AuditEntry { TsUtc = now, Who = "system", What = "completed_mock" });

        await _resets.ReplaceAsync(doc, ctx.CancellationToken);
        _log.LogInformation("reset_request_completed {Id} {UserEmail}", doc.Id, doc.UserEmail);

        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteAsJsonAsync(new ResponseDto(doc.Id, "Completed"), ctx.CancellationToken);
        return res;
    }

    private static async Task<HttpResponseData> BadRequest(HttpRequestData req, string msg)
    { var r = req.CreateResponse(HttpStatusCode.BadRequest); r.Headers.Add("Content-Type", "application/json"); await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); return r; }
    private static async Task<HttpResponseData> NotFound(HttpRequestData req, string msg)
    { var r = req.CreateResponse(HttpStatusCode.NotFound); r.Headers.Add("Content-Type", "application/json"); await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); return r; }
    private static async Task<HttpResponseData> Conflict(HttpRequestData req, string msg)
    { var r = req.CreateResponse(HttpStatusCode.Conflict); r.Headers.Add("Content-Type", "application/json"); await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); return r; }
}

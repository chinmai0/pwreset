using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using VoiceReset.Functions.Data;

namespace VoiceReset.Functions.Functions;

public sealed class ResetStatus
{
    private readonly ILogger<ResetStatus> _log;
    private readonly IResetsStore _resets;
    private readonly JsonSerializerOptions _json;

    public ResetStatus(ILogger<ResetStatus> log, IResetsStore resets)
    {
        _log = log;
        _resets = resets;
        _json = new(JsonSerializerDefaults.Web);
    }

    public sealed record StatusDto(
        string id, 
        string status, 
        DateTime requestedAtUtc, 
        DateTime expiresAtUtc,
        DateTime? passwordRetrievalExpiresAtUtc);

    [Function("ResetStatus")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "reset/{id}/status")]
        HttpRequestData req,
        string id,
        FunctionContext ctx)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            var r0 = req.CreateResponse(HttpStatusCode.BadRequest);
            r0.Headers.Add("Content-Type", "application/json");
            await r0.WriteStringAsync("{\"error\":\"id is required\"}");
            return r0;
        }

        var doc = await _resets.GetByIdAsync(id, ctx.CancellationToken);
        if (doc is null)
        {
            var r404 = req.CreateResponse(HttpStatusCode.NotFound);
            r404.Headers.Add("Content-Type", "application/json");
            await r404.WriteStringAsync("{\"error\":\"not found\"}");
            return r404;
        }

        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteAsJsonAsync(
            new StatusDto(
                doc.Id, 
                doc.Status.ToString(), 
                doc.RequestedAtUtc, 
                doc.TokenExpiresAtUtc,
                doc.PasswordRetrievalExpiresAtUtc),
            ctx.CancellationToken);
        return res;
    }
}

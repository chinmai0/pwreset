using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace VoiceReset.Functions.Functions;

public sealed class SpeechTokenGet
{
    private readonly ILogger<SpeechTokenGet> _log;
    private readonly IHttpClientFactory _httpFactory;
    private readonly IConfiguration _cfg;

    public SpeechTokenGet(ILogger<SpeechTokenGet> log, IHttpClientFactory httpFactory, IConfiguration cfg)
    {
        _log = log;
        _httpFactory = httpFactory;
        _cfg = cfg;
    }

    public sealed record SpeechTokenDto(string token, string region);

    [Function("SpeechTokenGet")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "speech-token")] HttpRequestData req,
        FunctionContext ctx)
    {
        var key = _cfg["SPEECH_KEY"];
        var region = _cfg["SPEECH_REGION"];

        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(region))
        {
            var r0 = req.CreateResponse(HttpStatusCode.ServiceUnavailable);
            r0.Headers.Add("Content-Type", "application/json");
            await r0.WriteStringAsync("{\"error\":\"Speech config missing. Set SPEECH_KEY and SPEECH_REGION.\"}");
            return r0;
        }

        var endpoint = $"https://{region}.api.cognitive.microsoft.com/sts/v1.0/issueToken";
        var client = _httpFactory.CreateClient();
        using var http = new HttpRequestMessage(HttpMethod.Post, endpoint);
        http.Headers.Add("Ocp-Apim-Subscription-Key", key);

        try
        {
            using var resp = await client.SendAsync(http, ctx.CancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                var rBad = req.CreateResponse(HttpStatusCode.BadGateway);
                rBad.Headers.Add("Content-Type", "application/json");
                await rBad.WriteStringAsync($"{{\"error\":\"Failed to get speech token ({(int)resp.StatusCode}).\"}}");
                return rBad;
            }

            var token = await resp.Content.ReadAsStringAsync(ctx.CancellationToken);
            var ok = req.CreateResponse(HttpStatusCode.OK);
            await ok.WriteAsJsonAsync(new SpeechTokenDto(token, region), ctx.CancellationToken);
            return ok;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "speech_token_error");
            var rErr = req.CreateResponse(HttpStatusCode.InternalServerError);
            rErr.Headers.Add("Content-Type", "application/json");
            await rErr.WriteStringAsync("{\"error\":\"Speech token fetch failed\"}");
            return rErr;
        }
    }
}



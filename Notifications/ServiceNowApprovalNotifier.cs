using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace VoiceReset.Functions.Notifications;

public sealed class ServiceNowApprovalNotifier : IApprovalNotifier
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly IConfiguration _cfg;
    private readonly ILogger<ServiceNowApprovalNotifier> _log;

    public ServiceNowApprovalNotifier(
        IHttpClientFactory httpFactory,
        IConfiguration cfg,
        ILogger<ServiceNowApprovalNotifier> log)
    {
        _httpFactory = httpFactory;
        _cfg = cfg;
        _log = log;
    }

    public async Task<bool> NotifySupervisorAsync(
        string requestId,
        string userEmail,
        string supervisorEmail,
        string? secondaryEmail,
        string token,
        string passwordRetrievalUrl,
        DateTime requestedAtUtc,
        bool includePasswordRetrievalLink,
        CancellationToken ct = default)
    {
        var baseUrl = (_cfg["SERVICENOW_BASE_URL"] ?? _cfg["SERVICENOW_INSTANCE"])?.Trim();
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            _log.LogWarning("ServiceNow base URL missing; skipping supervisor notification for {RequestId}", requestId);
            return false;
        }

        var client = _httpFactory.CreateClient();
        if (!baseUrl.EndsWith("/")) baseUrl += "/";

        var authHeader = BuildAuthHeader();
        if (authHeader is null)
        {
            _log.LogWarning("ServiceNow credentials missing; skipping supervisor notification for {RequestId}", requestId);
            return false;
        }

        client.DefaultRequestHeaders.Authorization = authHeader;
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        // Short, safe timeout so the function isn't held up
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));

        var table = string.IsNullOrWhiteSpace(_cfg["SERVICENOW_TABLE"])
            ? "incident"
            : _cfg["SERVICENOW_TABLE"]!.Trim();

        // Format timestamp in ServiceNow format (YYYY-MM-DD HH:MM:SS)
        var requestedAtFormatted = requestedAtUtc.ToString("yyyy-MM-dd HH:mm:ss");

        var notes = includePasswordRetrievalLink
            ? $"Password reset request.\n\nApproval Token: {token}\n\nPassword Retrieval Link (one-time use, expires in 10 minutes):\n{passwordRetrievalUrl}"
            : $"Password reset request.\n\nApproval Token: {token}";

        var payload = new
        {
            u_tt_status = "Pending",
            u_tt_user_mail = userEmail,
            u_tt_supervisor_mail = supervisorEmail,
            u_tt_sec_mail = secondaryEmail ?? string.Empty,
            u_tt_notes = notes,
            u_tt_requested_at = requestedAtFormatted
        };

        var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}api/now/table/{table}")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        try
        {
            using var resp = await client.SendAsync(req, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync(timeoutCts.Token);
                _log.LogError("ServiceNow incident create failed for {RequestId}. Status {Status}. Body: {Body}",
                    requestId, (int)resp.StatusCode, body);
                return false;
            }
            else
            {
                _log.LogInformation("ServiceNow incident created successfully for {RequestId}", requestId);
                return true;
            }
        }
        catch (OperationCanceledException)
        {
            _log.LogError("ServiceNow notification timed out for {RequestId}", requestId);
            return false;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "ServiceNow notification failed for {RequestId}", requestId);
            return false;
        }
    }

    private AuthenticationHeaderValue? BuildAuthHeader()
    {
        var user = _cfg["SERVICENOW_USERNAME"];
        var pass = _cfg["SERVICENOW_PASSWORD"];
        var bearer = _cfg["SERVICENOW_BEARER_TOKEN"];

        if (!string.IsNullOrWhiteSpace(user) && !string.IsNullOrWhiteSpace(pass))
        {
            var bytes = Encoding.UTF8.GetBytes($"{user}:{pass}");
            return new AuthenticationHeaderValue("Basic", Convert.ToBase64String(bytes));
        }

        if (!string.IsNullOrWhiteSpace(bearer))
        {
            return new AuthenticationHeaderValue("Bearer", bearer);
        }

        return null;
    }
}


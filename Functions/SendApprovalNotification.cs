using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using VoiceReset.Functions.Data;
using VoiceReset.Functions.Models;
using VoiceReset.Functions.Notifications;

namespace VoiceReset.Functions.Functions;

/// <summary>
/// Sends an email notification to the user with a direct link to retrieve their password.
/// Called by Logic App after approval.
/// </summary>
public sealed class SendApprovalNotification
{
    private readonly ILogger<SendApprovalNotification> _log;
    private readonly IResetsStore _resets;
    private readonly IUsersStore _users;
    private readonly IEmailService _emailService;
    private readonly IConfiguration _cfg;
    private readonly JsonSerializerOptions _json;

    public SendApprovalNotification(
        ILogger<SendApprovalNotification> log,
        IResetsStore resets,
        IUsersStore users,
        IEmailService emailService,
        IConfiguration cfg)
    {
        _log = log;
        _resets = resets;
        _users = users;
        _emailService = emailService;
        _cfg = cfg;
        _json = new(JsonSerializerDefaults.Web);
    }

    public sealed record NotificationRequestDto(string? requestId, string? ticketNumber);
    public sealed record NotificationResponseDto(bool sent, string message);

    [Function("SendApprovalNotification")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "notifications/approval")]
        HttpRequestData req,
        FunctionContext ctx)
    {
        // Parse request body
        NotificationRequestDto? body;
        try
        {
            using var stream = req.Body;
            body = await JsonSerializer.DeserializeAsync<NotificationRequestDto>(stream, _json, ctx.CancellationToken);
        }
        catch
        {
            return await BadRequest(req, "Invalid JSON");
        }

        if (string.IsNullOrWhiteSpace(body?.requestId) && string.IsNullOrWhiteSpace(body?.ticketNumber))
            return await BadRequest(req, "Either requestId or ticketNumber is required");

        // Get the reset request - support both GUID id and ticket number
        PasswordResetRequest? doc = null;
        
        if (!string.IsNullOrWhiteSpace(body.ticketNumber))
        {
            var ticketNumber = body.ticketNumber.Trim();
            doc = await _resets.GetByTicketNumberAsync(ticketNumber, ctx.CancellationToken);
            if (doc is null)
                return await NotFound(req, $"Request with ticket number '{ticketNumber}' not found");
        }
        else if (!string.IsNullOrWhiteSpace(body.requestId))
        {
            var requestId = body.requestId.Trim();
            doc = await _resets.GetByIdAsync(requestId, ctx.CancellationToken);
            if (doc is null)
                return await NotFound(req, $"Request '{requestId}' not found");
        }

        // Verify it's approved
        if (doc.Status != Models.ResetStatus.Approved)
            return await Conflict(req, $"Request is {doc.Status}, not approved");

        // Get user info to find secondary email
        var user = await _users.GetByEmailAsync(doc.UserEmail, ctx.CancellationToken);
        if (user is null)
            return await NotFound(req, $"User '{doc.UserEmail}' not found");

        if (string.IsNullOrWhiteSpace(user.SecondaryEmail))
            return await BadRequest(req, "User has no secondary email configured");

        // Build the direct retrieval URL using the document's GUID id
        var frontendBaseUrl = _cfg["FRONTEND_BASE_URL"]?.TrimEnd('/') ?? "http://localhost:4200";
        var retrievalUrl = $"{frontendBaseUrl}/retrieve/{doc.Id}";

        // Get expiry time
        var expiresAt = doc.PasswordRetrievalExpiresAtUtc ?? DateTime.UtcNow.AddMinutes(10);

        // Send the email
        var sent = await _emailService.SendPasswordRetrievalLinkAsync(
            doc.Id,
            doc.UserEmail,
            user.SecondaryEmail,
            retrievalUrl,
            expiresAt,
            ctx.CancellationToken);

        if (!sent)
        {
            _log.LogError("Failed to send approval notification email for {RequestId} (ticket: {TicketNumber})", 
                doc.Id, doc.ServiceNowTicketNumber);
            return await ServerError(req, "Failed to send email notification");
        }

        _log.LogInformation("Approval notification email sent successfully for {RequestId} (ticket: {TicketNumber}) to {SecondaryEmail}", 
            doc.Id, doc.ServiceNowTicketNumber, user.SecondaryEmail);

        var response = req.CreateResponse(HttpStatusCode.OK);
        await response.WriteAsJsonAsync(
            new NotificationResponseDto(true, "Notification sent successfully"),
            ctx.CancellationToken);
        return response;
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

    private static async Task<HttpResponseData> ServerError(HttpRequestData req, string msg)
    {
        var r = req.CreateResponse(HttpStatusCode.InternalServerError);
        r.Headers.Add("Content-Type", "application/json");
        await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}");
        return r;
    }
}


using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using VoiceReset.Functions.Data;
using VoiceReset.Functions.Models;
using VoiceReset.Functions.Security;
using VoiceReset.Functions.Notifications;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using ResetState = VoiceReset.Functions.Models.ResetStatus;

namespace VoiceReset.Functions.Functions;

public sealed class ResetRequest
{
    private readonly ILogger<ResetRequest> _log;
    private readonly IUsersStore _users;
    private readonly IResetsStore _resets;
    private readonly ITokenHasher _hasher;
    private readonly IApprovalNotifier _notifier;
    private readonly JsonSerializerOptions _json;
    private readonly int _ttlMinutes;
    private readonly bool _isDev;
    private readonly bool _autoApproveOnServiceNow;

    private static readonly Regex EmailRx =
        new(@"^[^\s@]+@[^\s@]+\.[^\s@]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public ResetRequest(
        ILogger<ResetRequest> log,
        IUsersStore users,
        IResetsStore resets,
        ITokenHasher hasher,
        IConfiguration cfg,
        IApprovalNotifier notifier)
    {
        _log = log;
        _users = users;
        _resets = resets;
        _hasher = hasher;
        _notifier = notifier;
        _json = new(JsonSerializerDefaults.Web);
        _ttlMinutes = int.TryParse(cfg["TOKEN_TTL_MINUTES"], out var m) ? m : 30;
        _isDev = string.Equals(cfg["AZURE_FUNCTIONS_ENVIRONMENT"], "Development", StringComparison.OrdinalIgnoreCase);
        _autoApproveOnServiceNow = string.Equals(cfg["AUTO_APPROVE_ON_SERVICENOW"], "true", StringComparison.OrdinalIgnoreCase);
    }

    public sealed record RequestDto(string? userEmail);
    public sealed record ResponseDto(string id, string status, DateTime expiresAtUtc, string? rawToken = null);

    [Function("ResetRequest")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "reset/request")]
        HttpRequestData req,
        FunctionContext ctx)
    {
        // ---- read body
        RequestDto? body;
        try
        {
            using var stream = req.Body;
            body = await JsonSerializer.DeserializeAsync<RequestDto>(stream, _json, ctx.CancellationToken);
        }
        catch
        {
            return await BadRequest(req, "Invalid JSON");
        }

        if (body is null || string.IsNullOrWhiteSpace(body.userEmail))
            return await BadRequest(req, "userEmail is required");

        var email = body.userEmail.Trim();
        if (!EmailRx.IsMatch(email) || email.Length > 256)
            return await BadRequest(req, "userEmail is invalid");

        // ---- validate user exists
        var user = await _users.GetByEmailAsync(email, ctx.CancellationToken);
        if (user is null)
            return await NotFound(req, $"User '{email}' not found");

        // ---- idempotency (optional MVP): header Idempotency-Key
        string? idem = req.Headers.TryGetValues("Idempotency-Key", out var v) ? v.FirstOrDefault() : null;
        if (idem is not null && idem.Length > 100)
            return await BadRequest(req, "Idempotency-Key too long");

        // ---- token gen (32 random bytes, url-safe)
        var tokenRaw = Base64Url(32);
        var tokenHash = _hasher.Hash(tokenRaw);

        // ---- build doc
        var now = DateTime.UtcNow;
        var id = Guid.NewGuid().ToString();
        var doc = new PasswordResetRequest
        {
            Id = id,
            UserEmail = user.Email,
            RequestedBy = user.Email,
            RequestedAtUtc = now,
            Status = ResetState.PendingApproval,
            TokenHash = tokenHash,
            TokenExpiresAtUtc = now.AddMinutes(_ttlMinutes),
            Approval = new ApprovalInfo { SupervisorEmail = user.SupervisorEmail },
            Audit = new()
            {
                new AuditEntry { TsUtc = now, Who = "system", What = "created" }
            },
            IdempotencyKey = idem,
            // TTL optional; leave null until you enable TTL at container level
        };

        // ---- persist
        await _resets.CreateAsync(doc, ctx.CancellationToken);

        // ---- notify supervisor via ServiceNow & conditionally auto-approve on success
        bool serviceNowSuccess = false;
        try
        {
            serviceNowSuccess = await _notifier.NotifySupervisorAsync(
                requestId: id,
                userEmail: user.Email,
                supervisorEmail: user.SupervisorEmail,
                secondaryEmail: user.SecondaryEmail,
                token: tokenRaw,
                requestedAtUtc: now,
                ct: ctx.CancellationToken);

            // Auto-approve if ServiceNow ticket was created successfully AND auto-approval is enabled
            if (serviceNowSuccess && _autoApproveOnServiceNow)
            {
                doc.Status = ResetState.Approved;
                doc.Approval.ApprovedAtUtc = DateTime.UtcNow;
                doc.Audit.Add(new AuditEntry 
                { 
                    TsUtc = DateTime.UtcNow, 
                    Who = "servicenow", 
                    What = "auto_approved_on_ticket_creation" 
                });
                
                await _resets.ReplaceAsync(doc, ctx.CancellationToken);
                
                _log.LogInformation("reset_request_auto_approved {Email} {RequestId} via ServiceNow ticket creation",
                    email, id);
            }
            else if (serviceNowSuccess && !_autoApproveOnServiceNow)
            {
                _log.LogInformation("ServiceNow ticket created for {RequestId}, awaiting manual approval (AUTO_APPROVE_ON_SERVICENOW=false)",
                    id);
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "servicenow_notify_failed {RequestId}", id);
        }

        // ---- telemetry (no KQL required to see in Search)
        _log.LogInformation("reset_request_created {Email} {RequestId} {Expires} {Status}",
            email, id, doc.TokenExpiresAtUtc, doc.Status);

        // MVP-only: log token in Development so you can approve without email
        if (_isDev)
        {
            _log.LogWarning("MVP ONLY (Dev): raw_token for {RequestId} = {Token}", id, tokenRaw);
        }

        // ---- response 201
        var res = req.CreateResponse(HttpStatusCode.Created);
        res.Headers.Add("Content-Type", "application/json");
        res.Headers.Add("Location", $"/api/reset/{id}/status");
        var payload = new ResponseDto(id, doc.Status.ToString(), doc.TokenExpiresAtUtc, _isDev ? tokenRaw : null);
        await res.WriteStringAsync(JsonSerializer.Serialize(payload, _json));

        return res;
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

    private static string Base64Url(int bytes)
    {
        Span<byte> b = stackalloc byte[bytes];
        RandomNumberGenerator.Fill(b);
        return Convert.ToBase64String(b).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }
}

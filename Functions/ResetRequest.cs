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
    private readonly IPasswordGenerator _passwordGen;
    private readonly IPasswordEncryptor _encryptor;
    private readonly IConfiguration _cfg;
    private readonly JsonSerializerOptions _json;
    private readonly int _ttlMinutes;
    private readonly int _passwordTtlMinutes;
    private readonly bool _isDev;
    private readonly bool _autoApproveOnServiceNow;
    private readonly string _approvalFlowMode; // classic | auto_approve | two_step

    private static readonly Regex EmailRx =
        new(@"^[^\s@]+@[^\s@]+\.[^\s@]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public ResetRequest(
        ILogger<ResetRequest> log,
        IUsersStore users,
        IResetsStore resets,
        ITokenHasher hasher,
        IConfiguration cfg,
        IApprovalNotifier notifier,
        IPasswordGenerator passwordGen,
        IPasswordEncryptor encryptor)
    {
        _log = log;
        _users = users;
        _resets = resets;
        _hasher = hasher;
        _notifier = notifier;
        _passwordGen = passwordGen;
        _encryptor = encryptor;
        _cfg = cfg;
        _json = new(JsonSerializerDefaults.Web);
        _ttlMinutes = int.TryParse(cfg["TOKEN_TTL_MINUTES"], out var m) ? m : 30;
        _passwordTtlMinutes = int.TryParse(cfg["PASSWORD_TTL_MINUTES"], out var p) ? p : 10;
        _isDev = string.Equals(cfg["AZURE_FUNCTIONS_ENVIRONMENT"], "Development", StringComparison.OrdinalIgnoreCase);
        _autoApproveOnServiceNow = string.Equals(cfg["AUTO_APPROVE_ON_SERVICENOW"], "true", StringComparison.OrdinalIgnoreCase);
        _approvalFlowMode = (cfg["APPROVAL_FLOW_MODE"] ?? "classic").Trim().ToLowerInvariant();
    }

    public sealed record RequestDto(string? userEmail);
    public sealed record ResponseDto(string id, string status, DateTime expiresAtUtc, string? rawToken = null);
    public sealed record SecondStageResponseDto(string id, string status, DateTime passwordRetrievalExpiresAtUtc);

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

        // two_step: if already approved, this call issues the retrieval link; if pending, block
        var isTwoStep = _approvalFlowMode == "two_step";
        if (isTwoStep)
        {
            var latest = await _resets.GetLatestForUserAsync(email, ctx.CancellationToken);
            if (latest is not null)
            {
                if (latest.Status == ResetState.PendingApproval)
                {
                    var r = req.CreateResponse(HttpStatusCode.Conflict);
                    r.Headers.Add("Content-Type", "application/json");
                    await r.WriteStringAsync("{\"error\":\"Request not approved yet\"}");
                    return r;
                }
                if (latest.Status == ResetState.Approved)
                {
                    // If there is a still-active retrieval link, avoid issuing another
                    if (!latest.PasswordRetrievedAtUtc.HasValue && latest.GeneratedPasswordHash is not null &&
                        latest.PasswordRetrievalExpiresAtUtc.HasValue && DateTime.UtcNow <= latest.PasswordRetrievalExpiresAtUtc.Value)
                    {
                        var r = req.CreateResponse(HttpStatusCode.Conflict);
                        r.Headers.Add("Content-Type", "application/json");
                        await r.WriteStringAsync("{\"error\":\"Password retrieval link already issued\"}");
                        return r;
                    }

                    // Generate new password and TTL
                    var now2 = DateTime.UtcNow;
                    var generatedPassword2 = _passwordGen.GeneratePassword(16);
                    var encryptedPassword2 = _encryptor.Encrypt(generatedPassword2);
                    latest.GeneratedPasswordHash = encryptedPassword2;
                    latest.PasswordRetrievedAtUtc = null;
                    latest.PasswordRetrievedFromIp = null;
                    latest.PasswordRetrievalExpiresAtUtc = now2.AddMinutes(_passwordTtlMinutes);
                    latest.Audit.Add(new AuditEntry { TsUtc = now2, Who = "system", What = "password_issued_post_approval" });

                    await _resets.ReplaceAsync(latest, ctx.CancellationToken);

                    // Send retrieval link via ServiceNow to secondary email (notes only)
                    var baseUrl2 = _cfg["FUNCTION_APP_BASE_URL"] ?? $"http://localhost:{_cfg["FUNCTIONS_HTTPWORKER_PORT"] ?? "7071"}";
                    if (!baseUrl2.EndsWith("/")) baseUrl2 += "/";
                    var passwordRetrievalUrl2 = $"{baseUrl2}api/reset/{latest.Id}/password";
                    try
                    {
                        await _notifier.NotifySupervisorAsync(
                            requestId: latest.Id,
                            userEmail: user.Email,
                            supervisorEmail: user.SupervisorEmail,
                            secondaryEmail: user.SecondaryEmail,
                            token: string.Empty,
                            passwordRetrievalUrl: passwordRetrievalUrl2,
                            requestedAtUtc: now2,
                            includePasswordRetrievalLink: true,
                            ct: ctx.CancellationToken);
                    }
                    catch (Exception ex)
                    {
                        _log.LogError(ex, "servicenow_notify_failed {RequestId}", latest.Id);
                    }

                    var res2 = req.CreateResponse(HttpStatusCode.Created);
                    res2.Headers.Add("Content-Type", "application/json");
                    await res2.WriteAsJsonAsync(new SecondStageResponseDto(latest.Id, latest.Status.ToString(), latest.PasswordRetrievalExpiresAtUtc!.Value), ctx.CancellationToken);
                    return res2;
                }
            }
        }

        // ---- token gen (32 random bytes, url-safe)
        var tokenRaw = Base64Url(32);
        var tokenHash = _hasher.Hash(tokenRaw);

        // ---- generate and encrypt password for one-time retrieval
        // In two_step mode, only generate password when already approved; otherwise generate now
        var shouldGeneratePasswordNow = !isTwoStep; // two_step: wait until approved
        string? encryptedPassword = null;
        if (shouldGeneratePasswordNow)
        {
            var generatedPassword = _passwordGen.GeneratePassword(16);
            encryptedPassword = _encryptor.Encrypt(generatedPassword);
        }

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
            // One-time password retrieval fields
            GeneratedPasswordHash = encryptedPassword,
            PasswordRetrievalExpiresAtUtc = shouldGeneratePasswordNow ? now.AddMinutes(_passwordTtlMinutes) : (DateTime?)null,
            // TTL optional; leave null until you enable TTL at container level
        };

        // ---- persist
        await _resets.CreateAsync(doc, ctx.CancellationToken);

        // ---- notify supervisor via ServiceNow & conditionally auto-approve on success
        // Build password retrieval URL
        var baseUrl = _cfg["FUNCTION_APP_BASE_URL"] ?? $"http://localhost:{_cfg["FUNCTIONS_HTTPWORKER_PORT"] ?? "7071"}";
        if (!baseUrl.EndsWith("/")) baseUrl += "/";
        var passwordRetrievalUrl = $"{baseUrl}api/reset/{id}/password";

        bool serviceNowSuccess = false;
        try
        {
            // Include retrieval link on initial ticket only if not two_step
            var includeLink = !isTwoStep;

            serviceNowSuccess = await _notifier.NotifySupervisorAsync(
                requestId: id,
                userEmail: user.Email,
                supervisorEmail: user.SupervisorEmail,
                secondaryEmail: user.SecondaryEmail,
                token: tokenRaw,
                passwordRetrievalUrl: passwordRetrievalUrl,
                requestedAtUtc: now,
                includePasswordRetrievalLink: includeLink,
                ct: ctx.CancellationToken);

            // Auto-approve if ServiceNow ticket was created successfully AND auto-approval is enabled
            if (serviceNowSuccess && _autoApproveOnServiceNow && !isTwoStep)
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
            else if (serviceNowSuccess && (!_autoApproveOnServiceNow || isTwoStep))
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
            _log.LogWarning("MVP ONLY (Dev): password_retrieval_url for {RequestId} = {Url}", id, passwordRetrievalUrl);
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

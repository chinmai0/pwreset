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
    private readonly IEmailService _emailService;
    private readonly IPasswordGenerator _passwordGen;
    private readonly IPasswordEncryptor _encryptor;
    private readonly IConfiguration _cfg;
    private readonly JsonSerializerOptions _json;
    private readonly int _ttlMinutes;
    private readonly int _passwordTtlMinutes;
    private readonly bool _isDev;
    private readonly bool _bypassSupervisorApproval;

    private static readonly Regex EmailRx =
        new(@"^[^\s@]+@[^\s@]+\.[^\s@]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public ResetRequest(
        ILogger<ResetRequest> log,
        IUsersStore users,
        IResetsStore resets,
        ITokenHasher hasher,
        IConfiguration cfg,
        IApprovalNotifier notifier,
        IEmailService emailService,
        IPasswordGenerator passwordGen,
        IPasswordEncryptor encryptor)
    {
        _log = log;
        _users = users;
        _resets = resets;
        _hasher = hasher;
        _notifier = notifier;
        _emailService = emailService;
        _passwordGen = passwordGen;
        _encryptor = encryptor;
        _cfg = cfg;
        _json = new(JsonSerializerDefaults.Web);
        _ttlMinutes = int.TryParse(cfg["TOKEN_TTL_MINUTES"], out var m) ? m : 30;
        _passwordTtlMinutes = int.TryParse(cfg["PASSWORD_TTL_MINUTES"], out var p) ? p : 10;
        _isDev = string.Equals(cfg["AZURE_FUNCTIONS_ENVIRONMENT"], "Development", StringComparison.OrdinalIgnoreCase);
        _bypassSupervisorApproval = string.Equals(cfg["BYPASS_SUPERVISOR_APPROVAL"], "true", StringComparison.OrdinalIgnoreCase);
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

        // TWO-STEP MODE: Check if user has an existing request
        // 1) Prefer pending container (fast, partitioned)
        var latest = await _resets.GetLatestPendingForUserAsync(email, ctx.CancellationToken);
        
        // 2) If not in pending, check main container (cross-partition)
        if (latest is null)
        {
            latest = await _resets.GetLatestForUserInMainAsync(email, ctx.CancellationToken);
        }
        if (latest is not null)
        {
            // Reject reuse of completed, rejected, or expired requests - require new approval cycle
            if (latest.Status == ResetState.Completed || 
                latest.Status == ResetState.Rejected || 
                latest.Status == ResetState.Expired)
            {
                _log.LogWarning("Attempted reuse of {Status} request {RequestId} by {Email}", 
                    latest.Status, latest.Id, email);
                
                var r = req.CreateResponse(HttpStatusCode.Conflict);
                r.Headers.Add("Content-Type", "application/json");
                await r.WriteStringAsync($"{{\"error\":\"Previous request is {latest.Status}. Please wait or contact your supervisor for a new approval.\"}}");
                return r;
            }
            
            // If bypass is enabled and request is pending, auto-approve it now
            if (_bypassSupervisorApproval && latest.Status == ResetState.PendingApproval)
            {
                var now0 = DateTime.UtcNow;
                latest.Status = ResetState.Approved;
                latest.Approval.ApprovedAtUtc = now0;
                latest.Audit.Add(new AuditEntry { TsUtc = now0, Who = "system", What = "auto_approved_bypass" });
                
                // Persist depending on container; handle 404 if doc moved between read and write
                try
                {
                    if (string.IsNullOrWhiteSpace(latest.ServiceNowTicketNumber))
                        await _resets.ReplacePendingAsync(latest, ctx.CancellationToken);
                    else
                        await _resets.ReplaceAsync(latest, ctx.CancellationToken);
                }
                catch (Microsoft.Azure.Cosmos.CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    // Doc moved to main container; fetch and update there
                    var refreshed = await _resets.GetByIdAsync(latest.Id, ctx.CancellationToken);
                    if (refreshed is not null)
                    {
                        refreshed.Status = latest.Status;
                        refreshed.Approval.ApprovedAtUtc = latest.Approval.ApprovedAtUtc;
                        refreshed.Audit.Add(new AuditEntry { TsUtc = now0, Who = "system", What = "auto_approved_bypass" });
                        await _resets.ReplaceAsync(refreshed, ctx.CancellationToken);
                        latest = refreshed;
                    }
                }
                
                _log.LogInformation("Request auto-approved via BYPASS_SUPERVISOR_APPROVAL for {RequestId}", latest.Id);
                
                // Now fall through to the Approved logic below to issue password
            }
            else if (latest.Status == ResetState.PendingApproval)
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
                
                // If retrieval link has expired without being retrieved, mark request as expired
                // This prevents indefinite reuse of approved requests
                if (!latest.PasswordRetrievedAtUtc.HasValue && latest.GeneratedPasswordHash is not null &&
                    latest.PasswordRetrievalExpiresAtUtc.HasValue && DateTime.UtcNow > latest.PasswordRetrievalExpiresAtUtc.Value)
                {
                    var now1 = DateTime.UtcNow;
                    latest.Status = ResetState.Expired;
                    latest.Audit.Add(new AuditEntry { TsUtc = now1, Who = "system", What = "retrieval_link_expired" });
                    
                    try
                    {
                        if (string.IsNullOrWhiteSpace(latest.ServiceNowTicketNumber))
                            await _resets.ReplacePendingAsync(latest, ctx.CancellationToken);
                        else
                            await _resets.ReplaceAsync(latest, ctx.CancellationToken);
                    }
                    catch (Microsoft.Azure.Cosmos.CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
                    {
                        var refreshed = await _resets.GetByIdAsync(latest.Id, ctx.CancellationToken);
                        if (refreshed is not null)
                        {
                            refreshed.Status = ResetState.Expired;
                            refreshed.Audit.Add(new AuditEntry { TsUtc = now1, Who = "system", What = "retrieval_link_expired" });
                            await _resets.ReplaceAsync(refreshed, ctx.CancellationToken);
                        }
                    }
                    
                    _log.LogWarning("Password retrieval link expired for {RequestId}, request marked as expired", latest.Id);
                    
                    var r = req.CreateResponse(HttpStatusCode.Conflict);
                    r.Headers.Add("Content-Type", "application/json");
                    await r.WriteStringAsync("{\"error\":\"Previous request has expired. Please submit a new request.\"}");
                    return r;
                }

                // Generate new password and TTL
                var now2 = DateTime.UtcNow;
                var generatedPassword2 = _passwordGen.GeneratePassword(16);
                var encryptedPassword2 = _encryptor.Encrypt(generatedPassword2);
                latest.GeneratedPasswordHash = encryptedPassword2;
                latest.PasswordGeneratedAtUtc = now2;
                latest.PasswordExpiresAtUtc = now2.AddDays(int.TryParse(_cfg["PASSWORD_EXPIRY_DAYS"], out var days) ? days : 90);
                latest.PasswordRetrievedAtUtc = null;
                latest.PasswordRetrievedFromIp = null;
                latest.PasswordRetrievalExpiresAtUtc = now2.AddMinutes(_passwordTtlMinutes);
                latest.Audit.Add(new AuditEntry { TsUtc = now2, Who = "system", What = "password_issued_post_approval" });

                // Persist change depending on container, with fallback if the doc moved containers
                try
                {
                    if (string.IsNullOrWhiteSpace(latest.ServiceNowTicketNumber))
                    {
                        await _resets.ReplacePendingAsync(latest, ctx.CancellationToken);
                    }
                    else
                    {
                        await _resets.ReplaceAsync(latest, ctx.CancellationToken);
                    }
                }
                catch (Microsoft.Azure.Cosmos.CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    // The document likely moved from PendingRequests to PasswordResetRequests1 between read and write.
                    // Try to locate it in the main container and update there.
                    var refreshed = await _resets.GetByIdAsync(latest.Id, ctx.CancellationToken);
                    if (refreshed is null)
                        throw; // give up; let the function return failure

                    // Copy the fields we just set on 'latest' onto 'refreshed' then persist in main
                    refreshed.GeneratedPasswordHash = latest.GeneratedPasswordHash;
                    refreshed.PasswordGeneratedAtUtc = latest.PasswordGeneratedAtUtc;
                    refreshed.PasswordExpiresAtUtc = latest.PasswordExpiresAtUtc;
                    refreshed.PasswordRetrievedAtUtc = latest.PasswordRetrievedAtUtc;
                    refreshed.PasswordRetrievedFromIp = latest.PasswordRetrievedFromIp;
                    refreshed.PasswordRetrievalExpiresAtUtc = latest.PasswordRetrievalExpiresAtUtc;
                    // Merge audit entries (append the last one we just added if needed)
                    if (latest.Audit?.Count > 0)
                    {
                        refreshed.Audit ??= new();
                        var newEntry = latest.Audit[^1];
                        refreshed.Audit.Add(new AuditEntry { TsUtc = newEntry.TsUtc, Who = newEntry.Who, What = newEntry.What });
                    }
                    await _resets.ReplaceAsync(refreshed, ctx.CancellationToken);
                    latest = refreshed; // continue using refreshed instance
                }

                // Send retrieval link directly via email to user's secondary email
                var baseUrl2 = _cfg["FUNCTION_APP_BASE_URL"] ?? $"http://localhost:{_cfg["FUNCTIONS_HTTPWORKER_PORT"] ?? "7071"}";
                if (!baseUrl2.EndsWith("/")) baseUrl2 += "/";
                var passwordRetrievalUrl2 = $"{baseUrl2}api/reset/{latest.Id}/password";
                
                // MVP-only: log password retrieval URL in Development
                if (_isDev)
                {
                    _log.LogWarning("MVP ONLY (Dev): password_retrieval_url for {RequestId} = {Url}", latest.Id, passwordRetrievalUrl2);
                }
                
                // Send email directly to secondary email (NOT via ServiceNow)
                if (string.IsNullOrWhiteSpace(user.SecondaryEmail))
                {
                    _log.LogWarning("No secondary email for user {UserEmail}, cannot send password retrieval link for {RequestId}", 
                        user.Email, latest.Id);
                }
                else
                {
                    try
                    {
                        var emailSent = await _emailService.SendPasswordRetrievalLinkAsync(
                            requestId: latest.Id,
                            userEmail: user.Email,
                            secondaryEmail: user.SecondaryEmail,
                            passwordRetrievalUrl: passwordRetrievalUrl2,
                            expiresAtUtc: latest.PasswordRetrievalExpiresAtUtc!.Value,
                            ct: ctx.CancellationToken);
                        
                        if (emailSent)
                        {
                            _log.LogInformation("Password retrieval email sent to {SecondaryEmail} for {RequestId}", 
                                user.SecondaryEmail, latest.Id);
                        }
                        else
                        {
                            _log.LogWarning("Failed to send password retrieval email to {SecondaryEmail} for {RequestId}", 
                                user.SecondaryEmail, latest.Id);
                        }
                    }
                    catch (Exception ex)
                    {
                        _log.LogError(ex, "email_send_failed for {RequestId} to {SecondaryEmail}", latest.Id, user.SecondaryEmail);
                    }
                }

                var res2 = req.CreateResponse(HttpStatusCode.Created);
                await res2.WriteAsJsonAsync(new SecondStageResponseDto(latest.Id, latest.Status.ToString(), latest.PasswordRetrievalExpiresAtUtc!.Value), ctx.CancellationToken);
                return res2;
            }
        }

        // ---- NEW REQUEST: Create initial ticket in ServiceNow (no password yet)
        var tokenRaw = Base64Url(32);
        var tokenHash = _hasher.Hash(tokenRaw);

        var now = DateTime.UtcNow;
        var id = Guid.NewGuid().ToString();
        var doc = new PasswordResetRequest
        {
            Id = id,
            UserEmail = user.Email,
            EmployeeId = user.EmployeeId,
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
            // Password will be generated after approval when user requests again
            GeneratedPasswordHash = null,
            PasswordRetrievalExpiresAtUtc = null,
        };

        // Create in pending container first (no ticket number yet)
        await _resets.CreatePendingAsync(doc, ctx.CancellationToken);

        // Notify supervisor via ServiceNow (without retrieval link on initial ticket)
        var baseUrl = _cfg["FUNCTION_APP_BASE_URL"] ?? $"http://localhost:{_cfg["FUNCTIONS_HTTPWORKER_PORT"] ?? "7071"}";
        if (!baseUrl.EndsWith("/")) baseUrl += "/";
        var passwordRetrievalUrl = $"{baseUrl}api/reset/{id}/password";

        try
        {
            var (success, ticketNumber) = await _notifier.NotifySupervisorAsync(
                requestId: id,
                userEmail: user.Email,
                supervisorEmail: user.SupervisorEmail,
                secondaryEmail: user.SecondaryEmail,
                token: tokenRaw,
                passwordRetrievalUrl: passwordRetrievalUrl,
                requestedAtUtc: now,
                includePasswordRetrievalLink: false, // No link on initial ticket
                ct: ctx.CancellationToken);
            
            if (success && !string.IsNullOrWhiteSpace(ticketNumber))
            {
                // Update the document with the ServiceNow ticket number and move to main container
                doc.ServiceNowTicketNumber = ticketNumber;
                await _resets.MoveToMainContainerAsync(doc, ctx.CancellationToken);
                _log.LogInformation("ServiceNow ticket {TicketNumber} created for {RequestId}, moved to main container, awaiting approval", ticketNumber, id);
            }
            else
            {
                // Keep in pending container if no ticket number
                _log.LogInformation("ServiceNow ticket created for {RequestId}, awaiting approval (ticket number not captured, remaining in pending)", id);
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

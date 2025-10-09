using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace VoiceReset.Functions.Notifications;

public sealed class AzureCommunicationEmailService : IEmailService
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly IConfiguration _cfg;
    private readonly ILogger<AzureCommunicationEmailService> _log;

    public AzureCommunicationEmailService(
        IHttpClientFactory httpFactory,
        IConfiguration cfg,
        ILogger<AzureCommunicationEmailService> log)
    {
        _httpFactory = httpFactory;
        _cfg = cfg;
        _log = log;
    }

    public async Task<bool> SendPasswordRetrievalLinkAsync(
        string requestId,
        string userEmail,
        string secondaryEmail,
        string passwordRetrievalUrl,
        DateTime expiresAtUtc,
        CancellationToken ct = default)
    {
        // Check if email service is configured
        var emailEndpoint = _cfg["AZURE_COMMUNICATION_EMAIL_ENDPOINT"]?.Trim();
        var emailApiKey = _cfg["AZURE_COMMUNICATION_EMAIL_API_KEY"]?.Trim();
        var fromAddress = _cfg["AZURE_COMMUNICATION_EMAIL_FROM"]?.Trim();

        // Fallback: Check for SendGrid configuration
        var sendGridApiKey = _cfg["SENDGRID_API_KEY"]?.Trim();
        var sendGridFromEmail = _cfg["SENDGRID_FROM_EMAIL"]?.Trim();

        // If Azure Communication Services is configured, use it
        if (!string.IsNullOrWhiteSpace(emailEndpoint) && !string.IsNullOrWhiteSpace(emailApiKey) && !string.IsNullOrWhiteSpace(fromAddress))
        {
            return await SendViaAzureCommunicationServicesAsync(requestId, userEmail, secondaryEmail, passwordRetrievalUrl, expiresAtUtc, emailEndpoint, emailApiKey, fromAddress, ct);
        }
        // Otherwise, use SendGrid if configured
        else if (!string.IsNullOrWhiteSpace(sendGridApiKey) && !string.IsNullOrWhiteSpace(sendGridFromEmail))
        {
            return await SendViaSendGridAsync(requestId, userEmail, secondaryEmail, passwordRetrievalUrl, expiresAtUtc, sendGridApiKey, sendGridFromEmail, ct);
        }
        else
        {
            _log.LogWarning("No email service configured. Set either Azure Communication Services (AZURE_COMMUNICATION_EMAIL_*) or SendGrid (SENDGRID_*) config. Falling back to logging only for {RequestId}", requestId);
            
            // In development/testing, just log the link
            _log.LogWarning("Password retrieval link for {UserEmail} (secondary: {SecondaryEmail}): {Url} (expires at {ExpiresAt})", 
                userEmail, secondaryEmail, passwordRetrievalUrl, expiresAtUtc);
            
            return true; // Return true so the flow continues in dev
        }
    }

    private async Task<bool> SendViaAzureCommunicationServicesAsync(
        string requestId,
        string userEmail,
        string secondaryEmail,
        string passwordRetrievalUrl,
        DateTime expiresAtUtc,
        string endpoint,
        string apiKey,
        string fromAddress,
        CancellationToken ct)
    {
        var client = _httpFactory.CreateClient();

        // Normalize settings: support either raw endpoint+apiKey or ACS connection string
        NormalizeAcsSettings(endpoint, apiKey, out var baseEndpoint, out var accessKey);

        if (string.IsNullOrWhiteSpace(baseEndpoint) || string.IsNullOrWhiteSpace(accessKey))
        {
            _log.LogError("ACS email configuration invalid (endpoint or key missing) for {RequestId}", requestId);
            return false;
        }

        // Ensure base endpoint is a valid absolute URI and ends with '/'
        if (!baseEndpoint!.EndsWith("/")) baseEndpoint += "/";
        
        // Build the full absolute URL (emails:send contains colon, so cannot be relative path)
        var fullUrl = $"{baseEndpoint}emails:send?api-version=2023-03-31";
        
        if (!Uri.TryCreate(fullUrl, UriKind.Absolute, out var requestUri))
        {
            _log.LogError("ACS endpoint is not a valid absolute URI: {Endpoint}", baseEndpoint);
            return false;
        }

        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        var expiryMinutes = Math.Round((expiresAtUtc - DateTime.UtcNow).TotalMinutes, 0);
        
        var payload = new
        {
            senderAddress = fromAddress,
            recipients = new
            {
                to = new[]
                {
                    new { address = secondaryEmail }
                }
            },
            content = new
            {
                subject = "Your Password Reset Link - Action Required",
                plainText = BuildPlainTextEmail(userEmail, passwordRetrievalUrl, expiryMinutes),
                html = BuildHtmlEmail(userEmail, passwordRetrievalUrl, expiryMinutes)
            }
        };

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

        try
        {
            var jsonPayload = JsonSerializer.Serialize(payload);
            var req = new HttpRequestMessage(HttpMethod.Post, fullUrl)
            {
                Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json")
            };

            // Choose auth mode: default to api-key unless explicitly set to hmac
            var authMode = (_cfg["AZURE_COMMUNICATION_EMAIL_AUTH"] ?? "api-key").Trim().ToLowerInvariant();
            if (authMode == "hmac")
            {
                AddAcsAuthenticationHeaders(req, requestUri!, accessKey!, jsonPayload);
            }
            else
            {
                // api-key header
                req.Headers.Remove("api-key");
                req.Headers.Add("api-key", accessKey!);
            }

            using var resp = await client.SendAsync(req, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync(timeoutCts.Token);
                _log.LogError("Azure Communication Email failed for {RequestId}. Status {Status}. Body: {Body}",
                    requestId, (int)resp.StatusCode, body);
                return false;
            }
            
            _log.LogInformation("Password retrieval email sent successfully to {SecondaryEmail} for {RequestId}", secondaryEmail, requestId);
            return true;
        }
        catch (OperationCanceledException)
        {
            _log.LogError("Email send timed out for {RequestId}", requestId);
            return false;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Email send failed for {RequestId}", requestId);
            return false;
        }
    }

    private static void NormalizeAcsSettings(
        string endpointOrConnectionString,
        string apiKeyOrMaybeEmpty,
        out string? endpoint,
        out string? key)
    {
        endpoint = null;
        key = null;

        var rawEndpoint = endpointOrConnectionString?.Trim();
        var rawKey = apiKeyOrMaybeEmpty?.Trim();

        // If the endpoint contains 'endpoint=' it's likely a connection string
        if (!string.IsNullOrEmpty(rawEndpoint) && rawEndpoint.IndexOf("endpoint=", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            // Parse ACS connection string: endpoint=...;accesskey=...
            var parts = rawEndpoint.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var part in parts)
            {
                var kv = part.Split('=', 2, StringSplitOptions.TrimEntries);
                if (kv.Length != 2) continue;
                var k = kv[0];
                var v = kv[1];
                if (k.Equals("endpoint", StringComparison.OrdinalIgnoreCase)) endpoint = v;
                if (k.Equals("accesskey", StringComparison.OrdinalIgnoreCase) || k.Equals("accessKey", StringComparison.OrdinalIgnoreCase)) key = v;
            }
        }
        else
        {
            endpoint = rawEndpoint;
        }

        // Prefer explicit api key parameter if provided
        if (!string.IsNullOrEmpty(rawKey))
        {
            key = rawKey;
        }
    }

    private static void AddAcsAuthenticationHeaders(HttpRequestMessage request, Uri requestUri, string accessKey, string contentBody)
    {
        // ACS requires HMAC-SHA256 authentication
        // Reference: https://learn.microsoft.com/en-us/rest/api/communication/
        
        var utcNow = DateTimeOffset.UtcNow;
        var dateHeader = utcNow.ToString("r"); // RFC1123 format
        var host = requestUri.Host;
        var pathAndQuery = requestUri.PathAndQuery;

        // Add required headers
        request.Headers.Remove("x-ms-date");
        request.Headers.Add("x-ms-date", dateHeader);
        request.Headers.Remove("x-ms-content-sha256");
        var contentHashB64 = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(contentBody)));
        request.Headers.Add("x-ms-content-sha256", contentHashB64);
        // Do not manually set Host; HttpClient will add it from the URI

        // Build the string to sign
        var method = request.Method.Method.ToUpperInvariant();
        var stringToSign = $"{method}\n{pathAndQuery}\n{dateHeader};{host};{contentHashB64}";

        // Compute HMAC-SHA256 signature
        var keyBytes = Convert.FromBase64String(accessKey);
        using var hmac = new HMACSHA256(keyBytes);
        var signatureBytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(stringToSign));
        var signature = Convert.ToBase64String(signatureBytes);

        // Add Authorization header
        // Format: HMAC-SHA256 SignedHeaders=x-ms-date;host;x-ms-content-sha256&Signature=<base64>
        var authParam = $"SignedHeaders=x-ms-date;host;x-ms-content-sha256&Signature={signature}";
        request.Headers.Authorization = new AuthenticationHeaderValue("HMAC-SHA256", authParam);
    }

    private async Task<bool> SendViaSendGridAsync(
        string requestId,
        string userEmail,
        string secondaryEmail,
        string passwordRetrievalUrl,
        DateTime expiresAtUtc,
        string apiKey,
        string fromEmail,
        CancellationToken ct)
    {
        var client = _httpFactory.CreateClient();
        
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        var expiryMinutes = Math.Round((expiresAtUtc - DateTime.UtcNow).TotalMinutes, 0);
        
        var payload = new
        {
            personalizations = new[]
            {
                new
                {
                    to = new[] { new { email = secondaryEmail } }
                }
            },
            from = new { email = fromEmail, name = "Password Reset System" },
            subject = "Your Password Reset Link - Action Required",
            content = new[]
            {
                new { type = "text/plain", value = BuildPlainTextEmail(userEmail, passwordRetrievalUrl, expiryMinutes) },
                new { type = "text/html", value = BuildHtmlEmail(userEmail, passwordRetrievalUrl, expiryMinutes) }
            }
        };

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));

        try
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "https://api.sendgrid.com/v3/mail/send")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };

            using var resp = await client.SendAsync(req, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync(timeoutCts.Token);
                _log.LogError("SendGrid email failed for {RequestId}. Status {Status}. Body: {Body}",
                    requestId, (int)resp.StatusCode, body);
                return false;
            }
            
            _log.LogInformation("Password retrieval email sent via SendGrid to {SecondaryEmail} for {RequestId}", secondaryEmail, requestId);
            return true;
        }
        catch (OperationCanceledException)
        {
            _log.LogError("SendGrid email send timed out for {RequestId}", requestId);
            return false;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "SendGrid email send failed for {RequestId}", requestId);
            return false;
        }
    }

    private static string BuildPlainTextEmail(string userEmail, string passwordRetrievalUrl, double expiryMinutes)
    {
        return $@"Password Reset Request Approved

Your password reset request for {userEmail} has been approved by your supervisor.

Click the link below to retrieve your temporary password:

{passwordRetrievalUrl}

IMPORTANT:
- This link expires in {expiryMinutes} minutes
- The link can only be used ONCE
- Do not share this link with anyone
- Change your password immediately after logging in

If you did not request this password reset, please contact your IT administrator immediately.";
    }

    private static string BuildHtmlEmail(string userEmail, string passwordRetrievalUrl, double expiryMinutes)
    {
        return $@"<!DOCTYPE html>
<html>
<head>
    <meta charset=""UTF-8"">
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
    <style>
        body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; max-width: 600px; margin: 0 auto; padding: 20px; }}
        .header {{ background-color: #0078d4; color: white; padding: 20px; text-align: center; border-radius: 5px 5px 0 0; }}
        .content {{ background-color: #f9f9f9; padding: 30px; border: 1px solid #ddd; }}
        .button {{ display: inline-block; padding: 12px 24px; background-color: #0078d4; color: white; text-decoration: none; border-radius: 5px; margin: 20px 0; }}
        .warning {{ background-color: #fff3cd; border-left: 4px solid #ffc107; padding: 15px; margin: 20px 0; }}
        .footer {{ text-align: center; color: #777; font-size: 12px; margin-top: 20px; }}
    </style>
</head>
<body>
    <div class=""header"">
        <h2>Password Reset Request Approved</h2>
    </div>
    <div class=""content"">
        <p>Your password reset request for <strong>{userEmail}</strong> has been approved by your supervisor.</p>
        
        <p>Click the button below to retrieve your temporary password:</p>
        
        <p style=""text-align: center;"">
            <a href=""{passwordRetrievalUrl}"" class=""button"">Retrieve Password</a>
        </p>
        
        <div class=""warning"">
            <strong>⚠️ IMPORTANT:</strong>
            <ul>
                <li>This link expires in <strong>{expiryMinutes} minutes</strong></li>
                <li>The link can only be used <strong>ONCE</strong></li>
                <li>Do not share this link with anyone</li>
                <li>Change your password immediately after logging in</li>
            </ul>
        </div>
        
        <p style=""font-size: 12px; color: #666;"">If the button doesn't work, copy and paste this link into your browser:<br>
        <a href=""{passwordRetrievalUrl}"">{passwordRetrievalUrl}</a></p>
    </div>
    <div class=""footer"">
        <p>If you did not request this password reset, please contact your IT administrator immediately.</p>
    </div>
</body>
</html>";
    }
}


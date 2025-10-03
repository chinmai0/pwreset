# ServiceNow Integration for Password Reset Approval

This directory contains the ServiceNow notification integration that sends approval tokens to supervisors via ServiceNow incidents.

## Overview

When a user requests a password reset via `POST /api/reset/request`, the system:
1. Creates a password reset request in Cosmos DB
2. Generates a secure approval token
3. **Sends a ServiceNow incident** to the supervisor containing the approval token

## Architecture

### Files
- **IApprovalNotifier.cs** - Interface for notification providers
- **ServiceNowApprovalNotifier.cs** - ServiceNow implementation using the Table API

### How It Works

The `ServiceNowApprovalNotifier`:
1. Looks up the supervisor's `sys_id` by email in ServiceNow's `sys_user` table
2. Creates an incident record in ServiceNow (default table: `incident`)
3. Assigns the incident to the supervisor
4. Includes the approval token in the incident description

## Configuration

Add these settings to your `local.settings.json` (local) or Azure App Settings (production):

```json
{
  "SERVICENOW_BASE_URL": "https://YOUR_INSTANCE.service-now.com/",
  "SERVICENOW_USERNAME": "your_servicenow_user",
  "SERVICENOW_PASSWORD": "your_servicenow_password",
  "SERVICENOW_TABLE": "u_tt_pwd_rst_req"
}
```

### Alternative: OAuth Bearer Token

Instead of username/password, you can use OAuth:

```json
{
  "SERVICENOW_BASE_URL": "https://YOUR_INSTANCE.service-now.com/",
  "SERVICENOW_BEARER_TOKEN": "your_oauth_access_token",
  "SERVICENOW_TABLE": "u_tt_pwd_rst_req"
}
```

### Configuration Options

| Setting | Required | Default | Description |
|---------|----------|---------|-------------|
| `SERVICENOW_BASE_URL` | Yes | - | Your ServiceNow instance URL (e.g., `https://dev12345.service-now.com/`) |
| `SERVICENOW_USERNAME` | Conditional | - | Basic auth username (required if not using bearer token) |
| `SERVICENOW_PASSWORD` | Conditional | - | Basic auth password (required if not using bearer token) |
| `SERVICENOW_BEARER_TOKEN` | Conditional | - | OAuth bearer token (alternative to username/password) |
| `SERVICENOW_TABLE` | No | `u_tt_pwd_rst_req` | ServiceNow table to create records in |

## ServiceNow Setup

### 1. Create ServiceNow User Account

Create a dedicated integration user with these permissions:
- **Table API Access**: `rest_service` role
- **User Table Read**: Access to query `sys_user` table
- **Incident Create**: Permission to create records in your target table (e.g., `incident`)

### 2. Configure Notifications (Optional)

To automatically email supervisors when incidents are created:

1. Go to **System Notification** > **Email** > **Notifications**
2. Create a new notification:
   - **Name**: Password Reset Approval Notification
   - **Table**: Incident (or your custom table)
   - **When to send**: Record inserted
   - **Who will receive**: Assigned to user
   - **Subject**: `Password reset approval needed for ${user_email}`
   - **Message**: Include token from the incident description

### 3. Custom Table Setup

This integration uses a custom table `u_tt_pwd_rst_req`. Create it in ServiceNow:

1. Go to **System Definition** > **Tables**
2. Create new table: `u_tt_pwd_rst_req`
3. Add fields:
   - `u_tt_status` (String) - Status of the request
   - `u_tt_user_mail` (String) - User's primary email
   - `u_tt_supervisor_mail` (String) - Supervisor's email
   - `u_tt_sec_mail` (String) - User's secondary email (optional)
   - `u_tt_notes` (String, Long text) - Request notes and token
   - `u_tt_requested_at` (Date/Time) - When request was created
4. Set `SERVICENOW_TABLE` to `u_tt_pwd_rst_req` in your configuration

## Error Handling

The implementation is **fail-safe**:
- Missing credentials → logs warning, continues without notification
- ServiceNow API errors → logs error, continues without notification
- Timeout (8 seconds) → logs error, continues without notification

This ensures that ServiceNow issues don't block password reset requests.

## Security Considerations

### Token Security
- The approval token is included in the incident description
- Consider encrypting the token field in ServiceNow
- Ensure only authorized users can view incidents

### Authentication
- Use dedicated integration account with minimal permissions
- Rotate credentials regularly
- Prefer OAuth over basic authentication in production

### Network
- ServiceNow calls use HTTPS only
- 8-second timeout prevents hanging requests
- Failed notifications are logged but don't block the workflow

## Testing

### Local Testing

1. Set up ServiceNow developer instance (free at https://developer.servicenow.com)
2. Configure `local.settings.json` with your instance details
3. Create a test user with a supervisor assigned
4. Send a reset request:

```bash
curl -X POST http://localhost:7117/api/reset/request \
  -H "Content-Type: application/json" \
  -d '{"userEmail": "test@example.com"}'
```

5. Check ServiceNow for the created incident

### Verify Integration

Check Application Insights or function logs for:
- ✅ `ServiceNow incident created for {RequestId}`
- ❌ `ServiceNow incident create failed for {RequestId}`
- ❌ `ServiceNow notification timed out for {RequestId}`

## Troubleshooting

### No incidents created

1. Check `SERVICENOW_BASE_URL` is correct (include trailing slash)
2. Verify credentials with ServiceNow REST API Explorer
3. Check function logs for error messages

### Supervisor not assigned

- Supervisor email must match a user in ServiceNow's `sys_user` table
- Verify supervisor email with:
  ```
  GET https://YOUR_INSTANCE.service-now.com/api/now/table/sys_user?sysparm_query=email=supervisor@example.com
  ```

### Authentication failures

- Basic auth: Ensure username/password are correct
- OAuth: Verify bearer token is not expired
- Check user has `rest_service` role in ServiceNow

## Extending the Integration

### Using a Different Notification Channel

To add email, SMS, or other notification channels:

1. Create a new class implementing `IApprovalNotifier`
2. Register in `Program.cs`:
   ```csharp
   builder.Services.AddSingleton<IApprovalNotifier, EmailApprovalNotifier>();
   ```

### Composite Notifications

To send notifications via multiple channels:

```csharp
public class CompositeApprovalNotifier : IApprovalNotifier
{
    private readonly IEnumerable<IApprovalNotifier> _notifiers;
    
    public async Task NotifySupervisorAsync(...)
    {
        await Task.WhenAll(_notifiers.Select(n => 
            n.NotifySupervisorAsync(...)));
    }
}
```

## Production Deployment

### Azure App Settings

Set in Azure Portal > Function App > Configuration:

```
SERVICENOW_BASE_URL = https://YOUR_INSTANCE.service-now.com/
SERVICENOW_USERNAME = integration_user
SERVICENOW_PASSWORD = @Microsoft.KeyVault(SecretUri=https://...)
SERVICENOW_TABLE = u_tt_pwd_rst_req
```

### Monitoring

Add Application Insights queries:

```kusto
// Failed ServiceNow notifications
traces
| where message contains "servicenow_notify_failed"
| project timestamp, requestId = customDimensions.RequestId

// ServiceNow success rate
traces
| where message contains "ServiceNow incident"
| summarize 
    Total = count(),
    Failed = countif(message contains "failed"),
    SuccessRate = 100.0 * countif(message contains "created") / count()
| project SuccessRate, Total, Failed
```

## API Reference

### IApprovalNotifier

```csharp
public interface IApprovalNotifier
{
    Task NotifySupervisorAsync(
        string requestId,        // Unique request identifier
        string userEmail,        // User requesting the reset
        string supervisorEmail,  // Supervisor who will approve
        string? secondaryEmail,  // User's secondary email (optional)
        string token,            // Approval token (send securely!)
        DateTime requestedAtUtc, // When the request was created
        CancellationToken ct = default);
}
```

### ServiceNow Record Format

The integration creates records in your custom table (`u_tt_pwd_rst_req`) with the following fields:

```json
{
  "u_tt_status": "Pending",
  "u_tt_user_mail": "user@example.com",
  "u_tt_supervisor_mail": "supervisor@example.com",
  "u_tt_sec_mail": "secondary@example.com",
  "u_tt_notes": "Password reset request. Token: <approval_token>",
  "u_tt_requested_at": "2025-10-03 14:30:00"
}
```

**Field Descriptions**:
- `u_tt_status`: Always set to "Pending" when created
- `u_tt_user_mail`: Email of the user requesting the password reset
- `u_tt_supervisor_mail`: Email of the user's supervisor who will approve
- `u_tt_sec_mail`: Secondary/alternate email for the user (optional)
- `u_tt_notes`: Contains description and the approval token
- `u_tt_requested_at`: Timestamp in ServiceNow format (YYYY-MM-DD HH:MM:SS)

## License

Part of the VoiceReset password reset system.


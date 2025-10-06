# Approval Modes Configuration Guide

## Quick Reference

The password reset system supports three approval mechanisms controlled by environment variables.

---

## 📋 Configuration Options

| Mode | Environment Variable | Behavior | Use Case |
|------|---------------------|----------|----------|
| **Manual Approval** | `AUTO_APPROVE_ON_SERVICENOW=false`<br>or not set (default) | Requests stay in `PendingApproval` status. Supervisor must approve using token via `/api/reset/approve` | Higher security, requires explicit supervisor approval |
| **Auto-Approval** | `AUTO_APPROVE_ON_SERVICENOW=true` | Requests automatically transition to `Approved` when ServiceNow ticket is successfully created | Streamlined process, ServiceNow email delivery is the approval |
| **Two-Step (Supervisor approves in ServiceNow, user requests again for link)** | `APPROVAL_FLOW_MODE=two_step` | First request creates ServiceNow ticket (no retrieval link). When supervisor approves in ServiceNow, ServiceNow calls our webhook to mark `Approved`. User sends a second request to receive a one-time 10m password retrieval link. If second request happens before approval, API returns 409 `Request not approved yet`. | Clear separation of approval (ServiceNow) and delivery (second request) |

---

## 🎯 Mode 1: Manual Approval (Default)

### Configuration
```json
{
  "AUTO_APPROVE_ON_SERVICENOW": "false"
}
```
*or simply omit the variable*

### Workflow
1. User requests password reset → Status: `PendingApproval`
2. ServiceNow ticket created with token
3. Status remains: `PendingApproval`
4. ServiceNow sends encrypted email to user's secondary email
5. **Supervisor approves** via `/api/reset/approve` endpoint with token
6. Status changes to: `Approved`

### When to Use
- ✅ You want explicit supervisor approval before password reset
- ✅ Compliance requires two-step verification
- ✅ Higher security requirements
- ✅ ServiceNow ticket is for record-keeping only

### API Response
```json
{
  "id": "abc-123",
  "status": "PendingApproval",
  "expiresAtUtc": "2025-10-04T10:00:00Z"
}
```

### Log Messages
```
ServiceNow incident created successfully for {RequestId}
ServiceNow ticket created for {RequestId}, awaiting manual approval (AUTO_APPROVE_ON_SERVICENOW=false)
reset_request_created {Email} {RequestId} {Expires} PendingApproval
```

---

## ⚡ Mode 2: Auto-Approval
## 🔁 Mode 3: Two-Step (Supervisor Approves in ServiceNow, Then User Requests Link)

### Configuration
```json
{
  "APPROVAL_FLOW_MODE": "two_step"
}
```

### Workflow
1. User requests password reset → Status: `PendingApproval` (no retrieval link generated)
2. ServiceNow ticket created with approval token
3. Supervisor approves in ServiceNow
4. ServiceNow calls our webhook `POST /api/servicenow/approval?code=<key>` with `{ requestId, approved: true }`
5. Our app marks the request `Approved`
6. User sends another request to `/api/reset/request` → System issues password retrieval link (one-time, 10m TTL) and posts it to ServiceNow (email from ServiceNow)

### Behavior on Early Second Request
- If the user requests again while status is `PendingApproval`, API returns `409 Conflict` with `{"error":"Request not approved yet"}`.

### API Endpoints Involved
- Create: `POST /api/reset/request`
- ServiceNow approval callback: `POST /api/servicenow/approval?code=<function-key>`
- Retrieve password: `GET /api/reset/{id}/password`

### ServiceNow Setup (Callback)
- Configure an outbound REST call on approval to invoke the callback endpoint with JSON:
```json
{ "requestId": "<id>", "approved": true, "approverEmail": "supervisor@example.com" }
```


### Configuration
```json
{
  "AUTO_APPROVE_ON_SERVICENOW": "true"
}
```

### Workflow
1. User requests password reset → Status: `PendingApproval`
2. ServiceNow ticket created with token
3. If ServiceNow creation **succeeds** → Status: `Approved` (automatic)
4. ServiceNow sends encrypted email to user's secondary email
5. No manual approval needed

### When to Use
- ✅ ServiceNow email delivery is considered sufficient approval
- ✅ Faster password reset process desired
- ✅ Trust in ServiceNow notification system
- ✅ ServiceNow ticket creation itself is the approval gate

### API Response
```json
{
  "id": "abc-123",
  "status": "Approved",
  "expiresAtUtc": "2025-10-04T10:00:00Z"
}
```

### Log Messages
```
ServiceNow incident created successfully for {RequestId}
reset_request_auto_approved {Email} {RequestId} via ServiceNow ticket creation
reset_request_created {Email} {RequestId} {Expires} Approved
```

### Audit Trail
```json
{
  "Audit": [
    { "ts": "2025-10-04T09:00:00Z", "who": "system", "what": "created" },
    { "ts": "2025-10-04T09:00:02Z", "who": "servicenow", "what": "auto_approved_on_ticket_creation" }
  ]
}
```

---

## 🛡️ Fail-Safe Behavior

### Both Modes: ServiceNow Failure
If ServiceNow ticket creation **fails** (network, credentials, timeout):
- Status remains: `PendingApproval`
- Manual approval via `/api/reset/approve` still available
- User can retry the request

**Logs:**
```
ServiceNow incident create failed for {RequestId}
```

---

## 🔧 Setting Up Each Mode

### Local Development

Edit `local.settings.json`:

**Manual Approval Mode:**
```json
{
  "Values": {
    "AUTO_APPROVE_ON_SERVICENOW": "false"
  }
}
```

**Auto-Approval Mode:**
```json
{
  "Values": {
    "AUTO_APPROVE_ON_SERVICENOW": "true"
  }
}
```

### Azure Function App

**Manual Approval Mode:**
```powershell
az functionapp config appsettings set `
  -g rg-voice-reset-sea-dev `
  -n fa-voice-reset-sea-dev `
  --settings AUTO_APPROVE_ON_SERVICENOW=false
```

**Auto-Approval Mode:**
```powershell
az functionapp config appsettings set `
  -g rg-voice-reset-sea-dev `
  -n fa-voice-reset-sea-dev `
  --settings AUTO_APPROVE_ON_SERVICENOW=true
```

---

## 📊 Comparison Table

| Feature | Manual Approval | Auto-Approval |
|---------|-----------------|---------------|
| **Initial Status** | PendingApproval | PendingApproval |
| **After ServiceNow Success** | PendingApproval | Approved |
| **Supervisor Action Required** | Yes (token via API) | No |
| **Speed** | Slower | Faster |
| **Security Level** | Higher | Moderate |
| **ServiceNow Role** | Notification only | Notification + Approval |
| **Fallback on ServiceNow Failure** | Manual approval available | Manual approval available |

---

## 🧪 Testing Both Modes

### Test Manual Approval Mode

```powershell
# 1. Set mode in local.settings.json
# "AUTO_APPROVE_ON_SERVICENOW": "false"

# 2. Request password reset
$body = @{ userEmail = 'john.smith@company.com' } | ConvertTo-Json
$r = Invoke-RestMethod -Method Post -Uri 'http://localhost:7071/api/reset/request' -Body $body -ContentType 'application/json'

# 3. Verify status is PendingApproval
$r.status  # Should be "PendingApproval"

# 4. Manual approval required
$approveBody = @{ id = $r.id; token = $r.rawToken } | ConvertTo-Json
Invoke-RestMethod -Method Post -Uri 'http://localhost:7071/api/reset/approve' -Body $approveBody -ContentType 'application/json'
```

### Test Auto-Approval Mode

```powershell
# 1. Set mode in local.settings.json
# "AUTO_APPROVE_ON_SERVICENOW": "true"

# 2. Request password reset
$body = @{ userEmail = 'john.smith@company.com' } | ConvertTo-Json
$r = Invoke-RestMethod -Method Post -Uri 'http://localhost:7071/api/reset/request' -Body $body -ContentType 'application/json'

# 3. Verify status is Approved (if ServiceNow succeeded)
$r.status  # Should be "Approved"

# 4. No manual approval needed!
```

---

## 💡 Recommendations

### Development/Testing
**Use**: Manual Approval Mode (`AUTO_APPROVE_ON_SERVICENOW=false`)
- Easier to test approval workflows
- Can see the full flow including token-based approval

### Production (High Security)
**Use**: Manual Approval Mode (`AUTO_APPROVE_ON_SERVICENOW=false`)
- Explicit supervisor approval required
- Audit trail shows manual approval

### Production (Streamlined)
**Use**: Auto-Approval Mode (`AUTO_APPROVE_ON_SERVICENOW=true`)
- Faster user experience
- ServiceNow email delivery is the approval gate
- Audit trail shows auto-approval

---

## 🔍 Monitoring

### Check Current Mode

Query Application Insights to see which mode is active:

```kusto
traces
| where message contains "awaiting manual approval" or message contains "auto_approved"
| extend Mode = iff(message contains "awaiting manual approval", "Manual", "Auto")
| summarize Count = count() by Mode
| project Mode, Count
```

### Track Approval Rates

```kusto
traces
| where message contains "reset_request_created"
| extend Status = extract("Status: ([A-Za-z]+)", 1, message)
| summarize 
    Total = count(),
    AutoApproved = countif(Status == "Approved"),
    ManualApproval = countif(Status == "PendingApproval")
| project Total, AutoApproved, ManualApproval, 
    AutoApprovalRate = 100.0 * AutoApproved / Total
```

---

## ❓ FAQ

**Q: Can I change modes without restarting the function app?**  
A: No. After changing `AUTO_APPROVE_ON_SERVICENOW`, restart the function app for the new configuration to take effect.

**Q: What happens to existing pending requests if I switch modes?**  
A: Existing requests in `PendingApproval` can still be manually approved via `/api/reset/approve`. The mode only affects **new** requests.

**Q: Can I use both modes simultaneously?**  
A: No. The mode is global for all requests. Choose one mode per environment.

**Q: What's the default if I don't set AUTO_APPROVE_ON_SERVICENOW?**  
A: Manual Approval Mode (false). This is the safer default.

**Q: Does auto-approval bypass security?**  
A: No. The request still requires successful ServiceNow ticket creation, and the password is sent encrypted via ServiceNow email to the user's verified secondary email.

---

## 📚 Related Documentation

- **SECONDARY_APPROVAL_MECHANISM.md** - Detailed implementation guide
- **SERVICENOW_INTEGRATION.md** - ServiceNow setup and configuration
- **pwreset-spec.md** - Full project specification

---

**Last Updated**: October 4, 2025  
**Configuration Variable**: `AUTO_APPROVE_ON_SERVICENOW`  
**Default Value**: `false` (Manual Approval Mode)


# Two-Step Password Reset Flow

## Overview

The password reset system uses a **two-step flow** where:
1. **Step 1**: User requests reset → ServiceNow ticket created → Supervisor approves in ServiceNow
2. **Step 2**: User requests again → System generates password & sends one-time retrieval link (10m TTL) to secondary email

---

## 🔧 Configuration

### Required Settings

```json
{
  "BYPASS_SUPERVISOR_APPROVAL": "false"  // Set to "true" to skip supervisor approval
}
```

### How It Works

| Setting | Behavior |
|---------|----------|
| `BYPASS_SUPERVISOR_APPROVAL=false` (default) | Requires supervisor approval via ServiceNow before issuing password link |
| `BYPASS_SUPERVISOR_APPROVAL=true` | Enables development-only manual bypass via `/api/dev/approve` button; no auto-approve |

---

## 📋 Flow Diagram

### Normal Flow (BYPASS_SUPERVISOR_APPROVAL=false)

```
1st Request: POST /api/reset/request
         ↓
   Create ServiceNow ticket (no password link)
         ↓
   Status: PendingApproval
         ↓
   User waits for supervisor approval
         ↓
   Supervisor approves in ServiceNow
         ↓
   ServiceNow calls: POST /api/servicenow/approval
         ↓
   Status: Approved
         ↓
2nd Request: POST /api/reset/request
         ↓
   Generate password + 10m TTL retrieval link
         ↓
   Send link to secondary email via ServiceNow
         ↓
   Return: 201 Created with expiry time
         ↓
User clicks link: GET /api/reset/{id}/password
         ↓
   Return password (one-time use)
```

### Dev Bypass Flow (BYPASS_SUPERVISOR_APPROVAL=true)

```
1st Request: POST /api/reset/request
         ↓
   Create ServiceNow ticket (no password link)
         ↓
   Status: PendingApproval
         ↓
Dev Button: POST /api/dev/approve (manual)
         ↓
Status: Approved
         ↓
2nd Request: POST /api/reset/request
         ↓
   Generate password + 10m TTL retrieval link
         ↓
   Send link to secondary email via ServiceNow
         ↓
   Return: 201 Created with expiry time
         ↓
User clicks link: GET /api/reset/{id}/password
         ↓
   Return password (one-time use)
```

---

## 🔐 API Endpoints

### 1. Create Reset Request (First Call)

```http
POST /api/reset/request
Content-Type: application/json

{
  "userEmail": "user@example.com"
}
```

**Response (201 Created):**
```json
{
  "id": "abc-123",
  "status": "PendingApproval",
  "expiresAtUtc": "2025-10-06T10:00:00Z",
  "rawToken": "..." // Only in Development mode
}
```

### 2. Request Password Link (Second Call, After Approval)

```http
POST /api/reset/request
Content-Type: application/json

{
  "userEmail": "user@example.com"
}
```

**Response (201 Created) - If approved:**
```json
{
  "id": "abc-123",
  "status": "Approved",
  "passwordRetrievalExpiresAtUtc": "2025-10-06T09:10:00Z"
}
```

**Response (409 Conflict) - If not yet approved:**
```json
{
  "error": "Request not approved yet"
}
```

**Response (409 Conflict) - If link already issued:**
```json
{
  "error": "Password retrieval link already issued"
}
```

### 3. ServiceNow Approval Callback

```http
POST /api/servicenow/approval?code=<function-key>
Content-Type: application/json

{
  "requestId": "abc-123",
  "approved": true,
  "approverEmail": "supervisor@example.com"
}
```

**Response (200 OK):**
```json
{
  "id": "abc-123",
  "status": "Approved"
}
```

### 4. Retrieve Password (One-Time)

```http
GET /api/reset/{id}/password
```

**Response (200 OK):**
```json
{
  "password": "A7$mK9xP2!qW5nTz"
}
```

**Response (410 Gone) - If already retrieved:**
```json
{
  "error": "Password has already been retrieved"
}
```

**Response (410 Gone) - If expired:**
```json
{
  "error": "Password retrieval link has expired"
}
```

---

## 🔄 ServiceNow Integration

### Initial Ticket (First Request)

**Payload sent to ServiceNow:**
```json
{
  "u_tt_status": "Pending",
  "u_tt_user_mail": "user@example.com",
  "u_tt_supervisor_mail": "supervisor@example.com",
  "u_tt_sec_mail": "secondary@example.com",
  "u_tt_notes": "Password reset request.\n\nApproval Token: AbCd1234...",
  "u_tt_requested_at": "2025-10-06 09:00:00"
}
```

**Note**: No password retrieval link included in initial ticket.

### Password Retrieval Ticket (Second Request, After Approval)

**Payload sent to ServiceNow:**
```json
{
  "u_tt_status": "Pending",
  "u_tt_user_mail": "user@example.com",
  "u_tt_supervisor_mail": "supervisor@example.com",
  "u_tt_sec_mail": "secondary@example.com",
  "u_tt_notes": "Password reset request.\n\n\n\nPassword Retrieval Link (one-time use, expires in 10 minutes):\nhttp://your-app.azurewebsites.net/api/reset/abc-123/password",
  "u_tt_requested_at": "2025-10-06 09:05:00"
}
```

**Note**: This ticket contains the retrieval link and is sent to the secondary email.

### Callback Setup (Required for Normal Flow)

Configure ServiceNow to call the approval callback when supervisor approves:

1. **Create Business Rule or Flow** on `u_tt_pwd_rst_req` table
2. **Trigger**: When status changes to "Approved"
3. **Action**: Outbound REST call to Function App
4. **URL**: `https://your-app.azurewebsites.net/api/servicenow/approval?code=<function-key>`
5. **Method**: POST
6. **Body**:
   ```json
   {
     "requestId": "<request_id_from_record>",
     "approved": true,
     "approverEmail": "<approver_email>"
   }
   ```

---

## 🧪 Testing

### Test Normal Flow (with Approval)

```powershell
# 1. First request
$body = @{ userEmail = 'user@example.com' } | ConvertTo-Json
$r1 = Invoke-RestMethod -Method Post `
  -Uri 'http://localhost:7071/api/reset/request' `
  -Body $body `
  -ContentType 'application/json'

Write-Host "Status: $($r1.status)"  # Should be "PendingApproval"

# 2. Try second request (should fail - not approved yet)
try {
    $r2 = Invoke-RestMethod -Method Post `
      -Uri 'http://localhost:7071/api/reset/request' `
      -Body $body `
      -ContentType 'application/json'
} catch {
    Write-Host "Expected error: $($_.Exception.Message)"  # "Request not approved yet"
}

# 3. Simulate ServiceNow approval callback
$approvalBody = @{
    requestId = $r1.id
    approved = $true
    approverEmail = 'supervisor@example.com'
} | ConvertTo-Json

Invoke-RestMethod -Method Post `
  -Uri 'http://localhost:7071/api/servicenow/approval?code=<function-key>' `
  -Body $approvalBody `
  -ContentType 'application/json'

# 4. Second request (should succeed now)
$r3 = Invoke-RestMethod -Method Post `
  -Uri 'http://localhost:7071/api/reset/request' `
  -Body $body `
  -ContentType 'application/json'

Write-Host "Status: $($r3.status)"  # Should be "Approved"
Write-Host "Password link expires: $($r3.passwordRetrievalExpiresAtUtc)"

# 5. Retrieve password
$pwd = Invoke-RestMethod -Method Get `
  -Uri "http://localhost:7071/api/reset/$($r3.id)/password"

Write-Host "Password: $($pwd.password)"
```

### Test Bypass Flow (BYPASS_SUPERVISOR_APPROVAL=true)

```powershell
# 1. First request
$body = @{ userEmail = 'user@example.com' } | ConvertTo-Json
$r1 = Invoke-RestMethod -Method Post `
  -Uri 'http://localhost:7071/api/reset/request' `
  -Body $body `
  -ContentType 'application/json'

Write-Host "Status: $($r1.status)"  # Should be "PendingApproval"

# 2. Second request (auto-approves with bypass enabled)
$r2 = Invoke-RestMethod -Method Post `
  -Uri 'http://localhost:7071/api/reset/request' `
  -Body $body `
  -ContentType 'application/json'

Write-Host "Status: $($r2.status)"  # Should be "Approved"
Write-Host "Password link expires: $($r2.passwordRetrievalExpiresAtUtc)"

# 3. Retrieve password
$pwd = Invoke-RestMethod -Method Get `
  -Uri "http://localhost:7071/api/reset/$($r2.id)/password"

Write-Host "Password: $($pwd.password)"
```

---

## 📊 Audit Trail

### Initial Request
```json
{
  "Audit": [
    { "ts": "2025-10-06T09:00:00Z", "who": "system", "what": "created" }
  ]
}
```

### After ServiceNow Approval
```json
{
  "Audit": [
    { "ts": "2025-10-06T09:00:00Z", "who": "system", "what": "created" },
    { "ts": "2025-10-06T09:05:00Z", "who": "supervisor@example.com", "what": "approved_in_servicenow" }
  ]
}
```

### After Password Issued
```json
{
  "Audit": [
    { "ts": "2025-10-06T09:00:00Z", "who": "system", "what": "created" },
    { "ts": "2025-10-06T09:05:00Z", "who": "supervisor@example.com", "what": "approved_in_servicenow" },
    { "ts": "2025-10-06T09:06:00Z", "who": "system", "what": "password_issued_post_approval" }
  ]
}
```

### After Password Retrieved
```json
{
  "Audit": [
    { "ts": "2025-10-06T09:00:00Z", "who": "system", "what": "created" },
    { "ts": "2025-10-06T09:05:00Z", "who": "supervisor@example.com", "what": "approved_in_servicenow" },
    { "ts": "2025-10-06T09:06:00Z", "who": "system", "what": "password_issued_post_approval" },
    { "ts": "2025-10-06T09:07:00Z", "who": "203.0.113.42", "what": "password_retrieved" }
  ]
}
```

### With Bypass Enabled
```json
{
  "Audit": [
    { "ts": "2025-10-06T09:00:00Z", "who": "system", "what": "created" },
    { "ts": "2025-10-06T09:01:00Z", "who": "system", "what": "auto_approved_bypass" },
    { "ts": "2025-10-06T09:01:05Z", "who": "system", "what": "password_issued_post_approval" }
  ]
}
```

---

## 🔍 Monitoring

### Application Insights Queries

#### Track Two-Step Requests
```kusto
traces
| where message contains "reset_request_created" 
| project timestamp, userEmail = customDimensions.Email, requestId = customDimensions.RequestId, status = customDimensions.Status
| order by timestamp desc
```

#### Track Approval Bypass Usage
```kusto
traces
| where message contains "auto_approved_bypass"
| summarize Count = count() by bin(timestamp, 1h)
| order by timestamp desc
```

#### Track Password Issuance After Approval
```kusto
traces
| where message contains "password_issued_post_approval"
| project timestamp, requestId = customDimensions.RequestId
| order by timestamp desc
```

---

## ⚙️ Local Development Setup

Add to `local.settings.json`:

```json
{
  "IsEncrypted": false,
  "Values": {
    "AzureWebJobsStorage": "UseDevelopmentStorage=true",
    "FUNCTIONS_WORKER_RUNTIME": "dotnet-isolated",
    
    "COSMOS_CONNECTION_STRING": "...",
    "COSMOS_DB": "PasswordResetDB",
    "COSMOS_USERS_CONTAINER": "Users",
    "COSMOS_RESETS_PENDING_CONTAINER": "PendingRequests",
    "COSMOS_RESETS_CONTAINER": "PasswordResetRequests1",
    
    "TOKEN_TTL_MINUTES": "30",
    "PASSWORD_TTL_MINUTES": "10",
    "AZURE_FUNCTIONS_ENVIRONMENT": "Development",
    
    "SERVICENOW_BASE_URL": "https://dev224065.service-now.com/",
    "SERVICENOW_USERNAME": "admin",
    "SERVICENOW_PASSWORD": "your_password",
    "SERVICENOW_TABLE": "u_tt_pwd_rst_req",
    
    "PASSWORD_ENCRYPTION_KEY": "YOUR_BASE64_KEY_HERE",
    "FUNCTION_APP_BASE_URL": "http://localhost:7071",
    
    "BYPASS_SUPERVISOR_APPROVAL": "false"
  }
}
```

---

## 🚀 Azure Deployment

```powershell
# Set configuration
az functionapp config appsettings set `
  -g rg-voice-reset-sea-dev `
  -n fa-voice-reset-sea-dev `
  --settings `
    BYPASS_SUPERVISOR_APPROVAL=false `
    PASSWORD_ENCRYPTION_KEY="<from-key-vault>" `
    PASSWORD_TTL_MINUTES=10 `
    FUNCTION_APP_BASE_URL="https://fa-voice-reset-sea-dev.azurewebsites.net"

# Get function key for ServiceNow callback
az functionapp function keys list `
  -g rg-voice-reset-sea-dev `
  -n fa-voice-reset-sea-dev `
  --function-name ServiceNowApprovalCallback `
  --query default -o tsv
```

---

## ✅ Benefits of Two-Step Flow

1. **Clear Separation**: Approval happens in ServiceNow, password delivery is separate
2. **Audit Trail**: Complete history of approval and password issuance
3. **Security**: Password only generated after approval
4. **Flexibility**: Bypass flag allows testing/emergency scenarios
5. **One-Time Use**: Password retrieval link expires after first use or 10 minutes

---

## 🆘 Troubleshooting

### Issue: "Request not approved yet" on second request

**Cause**: Supervisor hasn't approved in ServiceNow yet, or callback hasn't been triggered.

**Solution**:
1. Check ServiceNow ticket status
2. Verify callback is configured correctly
3. Check function logs for approval callback
4. If testing, use bypass mode: `BYPASS_SUPERVISOR_APPROVAL=true`

### Issue: Password link already issued

**Cause**: User already requested password link after approval.

**Solution**: Check email for the existing link, or wait for it to expire (10 minutes).

### Issue: Bypass not working

**Cause**: Configuration not set correctly.

**Solution**: Ensure `BYPASS_SUPERVISOR_APPROVAL=true` (case-insensitive) in app settings.

---

**Last Updated**: October 6, 2025


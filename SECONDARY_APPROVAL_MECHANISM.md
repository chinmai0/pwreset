# Secondary Approval Mechanism Implementation

## ✅ Implementation Complete

The secondary approval mechanism has been successfully implemented with **configurable approval modes**. You can choose between manual token-based approval or automatic approval upon ServiceNow ticket creation using an environment variable.

---

## 🎯 What Changed

### Overview
The system now supports **two approval mechanisms** controlled by the `AUTO_APPROVE_ON_SERVICENOW` environment variable:

1. **Manual Approval Mode** (`AUTO_APPROVE_ON_SERVICENOW=false` or not set) - Original behavior
   - Request stays in `PendingApproval` status after ServiceNow ticket creation
   - Requires supervisor to approve via `/api/reset/approve` with token
   
2. **Auto-Approval Mode** (`AUTO_APPROVE_ON_SERVICENOW=true`)
   - Request automatically transitions to `Approved` when ServiceNow ticket is successfully created
   - No manual token verification needed

### Flow Diagram

#### When AUTO_APPROVE_ON_SERVICENOW=true (Auto-Approval Mode)
```
User requests password reset
         ↓
System validates user exists
         ↓
Generate secure token + Create Cosmos DB record (Status: PendingApproval)
         ↓
Send ticket to ServiceNow
         ↓
    ┌────────────────┐
    │  ServiceNow    │
    │  Success?      │
    └────────────────┘
         ↓
    YES ↓        NO ↓
         ↓           ↓
Auto-approve    Status remains
Status: Approved    PendingApproval
         ↓              ↓
Return response    Return response
```

#### When AUTO_APPROVE_ON_SERVICENOW=false (Manual Approval Mode)
```
User requests password reset
         ↓
System validates user exists
         ↓
Generate secure token + Create Cosmos DB record (Status: PendingApproval)
         ↓
Send ticket to ServiceNow
         ↓
Status remains PendingApproval (regardless of ServiceNow success)
         ↓
Supervisor uses token to approve via /api/reset/approve
         ↓
Status: Approved
```

---

## ⚙️ Configuration

Add the following environment variable to control approval behavior:

### Environment Variable

**`AUTO_APPROVE_ON_SERVICENOW`**
- **Type**: String (boolean)
- **Values**: `"true"` or `"false"` (case-insensitive)
- **Default**: `false` (manual approval mode)
- **Description**: Controls whether requests are auto-approved upon successful ServiceNow ticket creation

### Local Development (`local.settings.json`)

```json
{
  "IsEncrypted": false,
  "Values": {
    "AzureWebJobsStorage": "UseDevelopmentStorage=true",
    "FUNCTIONS_WORKER_RUNTIME": "dotnet-isolated",
    
    "COSMOS_CONNECTION_STRING": "...",
    "COSMOS_DB": "PasswordResetDB",
    "COSMOS_USERS_CONTAINER": "Users",
    "COSMOS_RESETS_CONTAINER": "PasswordResetRequests",
    
    "TOKEN_TTL_MINUTES": "30",
    "AZURE_FUNCTIONS_ENVIRONMENT": "Development",
    
    "SERVICENOW_BASE_URL": "https://dev224065.service-now.com/",
    "SERVICENOW_USERNAME": "admin",
    "SERVICENOW_PASSWORD": "your_password",
    "SERVICENOW_TABLE": "u_tt_pwd_rst_req",
    
    "AUTO_APPROVE_ON_SERVICENOW": "true"
  }
}
```

### Azure Function App Settings

Add via Azure Portal or Azure CLI:

```powershell
# Enable auto-approval mode
az functionapp config appsettings set `
  -g rg-voice-reset-sea-dev `
  -n fa-voice-reset-sea-dev `
  --settings AUTO_APPROVE_ON_SERVICENOW=true

# Or disable auto-approval (manual approval mode)
az functionapp config appsettings set `
  -g rg-voice-reset-sea-dev `
  -n fa-voice-reset-sea-dev `
  --settings AUTO_APPROVE_ON_SERVICENOW=false
```

---

## 📝 Files Modified

### 1. **Notifications/IApprovalNotifier.cs**
- Changed return type from `Task` to `Task<bool>`
- Now returns `true` on successful notification, `false` on failure
- Added XML documentation

### 2. **Notifications/ServiceNowApprovalNotifier.cs**
- Updated to return `false` when:
  - Base URL is missing
  - Credentials are missing
  - HTTP request fails (non-2xx status code)
  - Request times out
  - Exception occurs
- Returns `true` when ServiceNow ticket is created successfully (2xx status code)

### 3. **Functions/ResetRequest.cs**
- Added `_autoApproveOnServiceNow` configuration field
- Reads `AUTO_APPROVE_ON_SERVICENOW` environment variable
- Captures the return value from `NotifySupervisorAsync`
- If `true` AND `AUTO_APPROVE_ON_SERVICENOW=true`, automatically updates the request:
  - Status → `Approved`
  - `Approval.ApprovedAtUtc` → current timestamp
  - Adds audit entry: `{ who: "servicenow", what: "auto_approved_on_ticket_creation" }`
  - Saves updated document to Cosmos DB
- Response reflects the actual status based on configuration

---

## 🔐 Secondary Email Support

The `User` model already includes the `SecondaryEmail` field:

```csharp
[JsonPropertyName("SecondaryEmail")]
public string? SecondaryEmail { get; set; }
```

This field is already being sent to ServiceNow in the `u_tt_sec_mail` field when creating tickets.

### To Add Secondary Email to Existing Users

Update your Cosmos DB `Users` container documents:

```json
{
  "id": "john.smith@company.com",
  "Email": "john.smith@company.com",
  "SupervisorEmail": "jane.doe@company.com",
  "SecondaryEmail": "john.personal@gmail.com",
  "Department": "Engineering",
  "FirstName": "John",
  "LastName": "Smith"
}
```

---

## 🧪 Testing the Changes

### Test Scenario 1: Auto-Approval Mode (AUTO_APPROVE_ON_SERVICENOW=true)

**Setup:** Set `AUTO_APPROVE_ON_SERVICENOW=true` in `local.settings.json`

```powershell
# Create a password reset request
$body = @{ userEmail = 'john.smith@company.com' } | ConvertTo-Json
$response = Invoke-RestMethod -Method Post `
  -Uri 'http://localhost:7071/api/reset/request' `
  -Body $body `
  -ContentType 'application/json'

# Check the response
$response
```

**Expected Response (when ServiceNow succeeds):**
```json
{
  "id": "c387ca9a-6b05-4247-9ab9-5bdb019077e0",
  "status": "Approved",  ← Auto-approved!
  "expiresAtUtc": "2025-10-03T10:26:53.945Z",
  "rawToken": "..." // Only in Development mode
}
```

**Logs to Check:**
```
ServiceNow incident created successfully for {RequestId}
reset_request_auto_approved {Email} {RequestId} via ServiceNow ticket creation
```

**Cosmos DB Document:**
```json
{
  "id": "c387ca9a-6b05-4247-9ab9-5bdb019077e0",
  "Status": "Approved",
  "Approval": {
    "SupervisorEmail": "supervisor@example.com",
    "ApprovedAtUtc": "2025-10-03T09:26:55.123Z"
  },
  "Audit": [
    {
      "ts": "2025-10-03T09:26:53.945Z",
      "who": "system",
      "what": "created"
    },
    {
      "ts": "2025-10-03T09:26:55.123Z",
      "who": "servicenow",
      "what": "auto_approved_on_ticket_creation"
    }
  ]
}
```

---

### Test Scenario 2: Manual Approval Mode (AUTO_APPROVE_ON_SERVICENOW=false)

**Setup:** Set `AUTO_APPROVE_ON_SERVICENOW=false` or omit the variable in `local.settings.json`

```powershell
# Create a password reset request
$body = @{ userEmail = 'john.smith@company.com' } | ConvertTo-Json
$response = Invoke-RestMethod -Method Post `
  -Uri 'http://localhost:7071/api/reset/request' `
  -Body $body `
  -ContentType 'application/json'

$response
```

**Expected Response (even when ServiceNow succeeds):**
```json
{
  "id": "d497db0b-7c16-5358-0cba-6edc130088f1",
  "status": "PendingApproval",  ← Stays pending for manual approval
  "expiresAtUtc": "2025-10-03T10:26:53.945Z",
  "rawToken": "..." // Only in Development mode
}
```

**Logs to Check:**
```
ServiceNow incident created successfully for {RequestId}
ServiceNow ticket created for {RequestId}, awaiting manual approval (AUTO_APPROVE_ON_SERVICENOW=false)
reset_request_created {Email} {RequestId} {Expires} PendingApproval
```

**Manual Approval Required:**
```powershell
# Supervisor must approve with token
$approveBody = @{ 
  id = $response.id
  token = $response.rawToken  # From Dev mode
} | ConvertTo-Json

Invoke-RestMethod -Method Post `
  -Uri 'http://localhost:7071/api/reset/approve' `
  -Body $approveBody `
  -ContentType 'application/json'
```

---

### Test Scenario 3: Failed ServiceNow Ticket Creation (Any Mode)

**Setup:** Temporarily use invalid ServiceNow credentials or URL

```powershell
# Same request as above
$body = @{ userEmail = 'john.smith@company.com' } | ConvertTo-Json
$response = Invoke-RestMethod -Method Post `
  -Uri 'http://localhost:7071/api/reset/request' `
  -Body $body `
  -ContentType 'application/json'

$response
```

**Expected Response:**
```json
{
  "id": "d497db0b-7c16-5358-0cba-6edc130088f1",
  "status": "PendingApproval",  ← Remains pending
  "expiresAtUtc": "2025-10-03T10:26:53.945Z",
  "rawToken": "..." // Only in Development mode
}
```

**Logs to Check:**
```
ServiceNow incident create failed for {RequestId}
reset_request_created {Email} {RequestId} {Expires} PendingApproval
```

---

## 🔄 Workflow States

### With Successful ServiceNow Integration

```
PendingApproval (created)
         ↓
  [ServiceNow Success]
         ↓
Approved (auto-approved)
         ↓
  [Manual/System Complete]
         ↓
Completed
```

### With Failed ServiceNow Integration

```
PendingApproval (created)
         ↓
  [ServiceNow Failed]
         ↓
PendingApproval (stays pending)
         ↓
  [Manual Approval via /api/reset/approve]
         ↓
Approved
         ↓
Completed
```

---

## 📊 Audit Trail

Every auto-approval creates a clear audit trail:

```json
{
  "Audit": [
    {
      "ts": "2025-10-03T09:26:53.945Z",
      "who": "system",
      "what": "created"
    },
    {
      "ts": "2025-10-03T09:26:55.123Z",
      "who": "servicenow",
      "what": "auto_approved_on_ticket_creation"
    }
  ]
}
```

This makes it easy to distinguish between:
- Auto-approvals (who: "servicenow")
- Manual approvals via token (who: "supervisor")

---

## 🚀 Deployment

### Local Testing

1. Ensure `local.settings.json` has valid ServiceNow credentials:
```json
{
  "SERVICENOW_BASE_URL": "https://dev224065.service-now.com/",
  "SERVICENOW_USERNAME": "admin",
  "SERVICENOW_PASSWORD": "your_password",
  "SERVICENOW_TABLE": "u_tt_pwd_rst_req"
}
```

2. Start the function app:
```powershell
func start --port 7071
```

3. Test with a real user that has `SecondaryEmail`:
```powershell
$body = @{ userEmail = 'john.smith@company.com' } | ConvertTo-Json
Invoke-RestMethod -Method Post `
  -Uri 'http://localhost:7071/api/reset/request' `
  -Body $body `
  -ContentType 'application/json'
```

### Azure Deployment

```powershell
# Build and publish
dotnet publish -c Release -o ./publish

# Create zip
Compress-Archive -Path publish\* -DestinationPath site.zip -Force

# Deploy
az functionapp deployment source config-zip `
  -g rg-voice-reset-sea-dev `
  -n fa-voice-reset-sea-dev `
  --src site.zip
```

---

## 🔍 Monitoring

### Application Insights Queries

#### Check Auto-Approval Rate
```kusto
traces
| where message contains "reset_request_created" or message contains "reset_request_auto_approved"
| extend IsAutoApproved = message contains "auto_approved"
| summarize 
    Total = countif(message contains "reset_request_created"),
    AutoApproved = countif(IsAutoApproved),
    AutoApprovalRate = 100.0 * countif(IsAutoApproved) / countif(message contains "reset_request_created")
| project Total, AutoApproved, AutoApprovalRate
```

#### Find Requests That Weren't Auto-Approved
```kusto
traces
| where message contains "reset_request_created" and message contains "PendingApproval"
| project timestamp, email = customDimensions.Email, requestId = customDimensions.RequestId
| order by timestamp desc
```

---

## 🎉 Benefits

### 1. **Faster Processing**
- No manual approval step needed when ServiceNow succeeds
- Immediate transition to `Approved` status

### 2. **Fail-Safe Design**
- If ServiceNow fails, request remains in `PendingApproval`
- Manual approval via `/api/reset/approve` still works

### 3. **Clear Audit Trail**
- Easy to identify auto-approved vs manually-approved requests
- Full history maintained in Cosmos DB

### 4. **Backward Compatible**
- Existing manual approval endpoint still works
- No breaking changes to API contracts

---

## 📋 Next Steps

1. ✅ **Test locally** with valid ServiceNow credentials
2. ✅ **Verify** Cosmos DB shows `Approved` status and correct audit trail
3. ✅ **Check** ServiceNow table receives the record
4. ✅ **Deploy** to Azure Function App
5. ⏭️ Configure ServiceNow to send encrypted emails with password
6. ⏭️ Set up monitoring alerts for failed auto-approvals

---

## 🆘 Troubleshooting

### Issue: Requests not auto-approving

**Possible Causes:**
1. ServiceNow credentials invalid
2. ServiceNow table doesn't exist
3. Network/timeout issues

**Solution:**
Check function logs for:
```
ServiceNow incident create failed for {RequestId}
```

### Issue: Auto-approval happens but email not sent

**Cause:** ServiceNow email configuration not set up

**Solution:** Configure ServiceNow notifications to send emails when records are created in `u_tt_pwd_rst_req` table.

---

**Status**: ✅ **READY FOR TESTING**

Build Status: ✅ **SUCCESS** (0 Warnings, 0 Errors)


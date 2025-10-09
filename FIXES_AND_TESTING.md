# Fixes Applied and Testing Instructions

## Issues Fixed

### 1. **HTTP 500 Error - Duplicate Content-Type Header**
**Problem:** The function was throwing `System.FormatException: Cannot add value because header 'Content-Type' does not support multiple values.`

**Root Cause:** In `Functions/ResetRequest.cs` line 170, we were manually adding `Content-Type` header AND then calling `WriteAsJsonAsync()`, which also sets the `Content-Type` header.

**Fix:** Removed the manual `Content-Type` header before `WriteAsJsonAsync()` call. The `WriteAsJsonAsync()` method automatically sets the correct content type.

### 2. **Logic Flow Issue - Bypass Auto-Approval**
**Problem:** When `BYPASS_SUPERVISOR_APPROVAL=true`, the first request would auto-approve, but then the code would still check for pending status and return 409.

**Root Cause:** The code used `if` statements instead of `else if`, causing it to check pending status even after auto-approving.

**Fix:** Changed line 116 from `if` to `else if` to ensure proper flow control. Now when auto-approval happens, it falls through to the Approved logic.

### 3. **Missing Development Logging**
**Problem:** Password retrieval URLs weren't being logged in development mode when issued after approval.

**Fix:** Added development logging at lines 154-157 to log the password retrieval URL whenever a password link is issued.

## Current Two-Step Flow (with Bypass Enabled)

When `BYPASS_SUPERVISOR_APPROVAL=true`:

1. **First Request** (`POST /api/reset/request`):
   - Creates a new reset request with status `PendingApproval`
   - Returns 201 Created with the request ID and status
   - Sends initial ServiceNow ticket (without password link)

2. **Second Request** (`POST /api/reset/request` with same email):
   - Finds the existing `PendingApproval` request
   - Auto-approves it immediately (bypass enabled)
   - Generates password and creates retrieval link
   - Returns 201 Created with password expiry time
   - Updates ServiceNow ticket with password retrieval link
   - **Logs password retrieval URL to console in Development mode**

3. **Retrieve Password** (`GET /api/reset/{id}/password`):
   - Returns the generated password (one-time use)
   - Marks request as retrieved

## Testing Instructions

### Prerequisites
- Ensure your Azure Functions are running: `func start`
- Ensure you have a user in Cosmos DB Users container (e.g., `john.smith@company.com`)

### Clean Slate Testing

If you encounter **409 Conflict** errors, it means there's an existing reset request from a previous test. To clean up:

#### Option 1: Delete via Azure Portal
1. Open [Azure Portal](https://portal.azure.com)
2. Navigate to your Cosmos DB: **passwordreset-cosmos**
3. Go to **Data Explorer**
4. Expand: **PasswordResetDB > PasswordResetRequests1 > Items**
5. Find document with `userEmail = "john.smith@company.com"`
6. Delete it

#### Option 2: Use Helper Script
```powershell
.\delete-reset-request.ps1
```
This will show you instructions to delete the request.

### Run the Test

```powershell
.\test-flow3.ps1
```

### Expected Output

```
--- Starting Two-Step Flow Test (Bypass Enabled) ---

1. Making first request to /api/reset/request...
   First Request Response Status: PendingApproval
   Request ID: <guid>

2. Making second request to /api/reset/request (triggers bypass approval and link issuance)...
   Second Request Response Status: Approved
   Password link expires: <timestamp>

✅ Request successfully auto-approved and password link issued (Bypass Enabled).

3. Retrieving password from /api/reset/<guid>/password...
   Generated Password: <16-char password>

4. Attempting to retrieve password again (should fail)...
   Expected error: The remote server returned an error: (410) Gone.
✅ Correctly failed: Password has already been retrieved.

--- Test Complete ---
```

### Expected Console Logs (from func host)

You should see in the Azure Functions console:

```
[timestamp] reset_request_created john.smith@company.com {RequestId} ...
[timestamp] MVP ONLY (Dev): raw_token for {RequestId} = <token>
[timestamp] MVP ONLY (Dev): password_retrieval_url for {RequestId} = http://localhost:7071/api/reset/{id}/password
[timestamp] ServiceNow ticket created for {RequestId}, awaiting approval
[timestamp] Request auto-approved via BYPASS_SUPERVISOR_APPROVAL for {RequestId}
[timestamp] MVP ONLY (Dev): password_retrieval_url for {RequestId} = http://localhost:7071/api/reset/{id}/password
[timestamp] password_retrieved {RequestId} ...
```

## Troubleshooting

### Still Getting 409 Conflict?
- Make sure you deleted the old reset request from Cosmos DB
- Or change `$userEmail` in test-flow3.ps1 to a different user

### ServiceNow Errors?
- These are non-blocking. The flow will continue even if ServiceNow notification fails.
- Check your `SERVICENOW_*` settings in `local.settings.json`

### Password Retrieval Link Not Logged?
- Ensure `AZURE_FUNCTIONS_ENVIRONMENT=Development` in `local.settings.json`
- Check the second request logs (after auto-approval)

## Configuration Reference

Key settings in `local.settings.json`:

- `BYPASS_SUPERVISOR_APPROVAL`: `"true"` - Auto-approves on second request
- `AZURE_FUNCTIONS_ENVIRONMENT`: `"Development"` - Enables dev logging
- `TOKEN_TTL_MINUTES`: `"30"` - Approval token expiry
- `PASSWORD_TTL_MINUTES`: `"10"` - Password retrieval link expiry (default if not set)


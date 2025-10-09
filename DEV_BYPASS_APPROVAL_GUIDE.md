# Development Bypass Approval Feature

## Overview

This feature adds a manual approval bypass button in the frontend during development, allowing developers to test the password retrieval flow without waiting for actual supervisor approval.

## Features

### Backend: Dev Approval Endpoint

**File:** `Functions/DevApprovalBypass.cs`

- **Route:** `POST /api/dev/approve`
- **Authorization Level:** Anonymous (but restricted to dev environment)
- **Requirements:**
  - `AZURE_FUNCTIONS_ENVIRONMENT` must be `Development`
  - `BYPASS_SUPERVISOR_APPROVAL` must be `true`

**Request Body:**
```json
{
  "requestId": "abc-123-def-456",
  "userEmail": "user@example.com"
}
```

**Response:**
```json
{
  "id": "abc-123-def-456",
  "status": "Approved",
  "message": "Request approved via dev bypass"
}
```

**Security:**
- Only available when both development mode AND bypass flag are enabled
- Returns 403 Forbidden in production
- Logs all bypass approvals for audit trail

### Frontend: Bypass Button

**Files:**
- `frontend/src/app/core/services/ticket.ts` - Added `devApproveRequest()` method
- `frontend/src/app/features/status/ticket-stepper.ts` - Added bypass logic
- `frontend/src/app/features/status/ticket-stepper.html` - Added bypass button UI
- `frontend/src/styles.css` - Added `btn--warning` style

**UI Behavior:**
- Button only appears when:
  1. `environment.production` is `false`
  2. A ticket has been created (`ticketId` exists)
  3. Request is not yet approved (`!approved`)
- Button styled with warning color (orange) to indicate dev-only feature
- Shows clear warning message: "⚠️ Development feature: Manually approve without supervisor"

## Usage Flow

### 1. Create Request
```
User clicks "Get Password" → Request created → Shows "Pending Approval" status
```

### 2. Manual Bypass (Development Only)
```
Developer clicks "🔓 Bypass Approval (Dev Only)" button
    ↓
Backend approves the request
    ↓
Success toast: "Request approved! Now click 'Get Password' again to retrieve it."
```

### 3. Retrieve Password
```
User clicks "Get Password" again → Backend issues password → Email sent
```

## Difference from Auto-Approve

### Auto-Approve (existing feature)
- **Location:** `Functions/ResetRequest.cs` (lines 108-118)
- **Trigger:** Automatic when calling `/api/reset/request` the second time
- **Configuration:** `BYPASS_SUPERVISOR_APPROVAL=true`
- **Behavior:** Silently approves and immediately issues password in one call
- **Use Case:** Completely skip approval step for testing

### Manual Bypass (new feature)
- **Location:** `Functions/DevApprovalBypass.cs`
- **Trigger:** Manual button click in frontend
- **Configuration:** `BYPASS_SUPERVISOR_APPROVAL=true` + `AZURE_FUNCTIONS_ENVIRONMENT=Development`
- **Behavior:** Approves on demand, requires second call to get password
- **Use Case:** Test the approval step separately, or test non-approved states

## Configuration

### Backend Settings (local.settings.json)
```json
{
  "Values": {
    "AZURE_FUNCTIONS_ENVIRONMENT": "Development",
    "BYPASS_SUPERVISOR_APPROVAL": "true"
  }
}
```

### Frontend Settings
Development mode is detected automatically via:
```typescript
isDev = !environment.production;
```

## Testing the Feature

### Test Scenario 1: Manual Approval
1. Start the application in development mode
2. Complete voice capture and email confirmation
3. Click "Get Password" - creates pending request
4. Note the ticket status shows "Pending Approval"
5. Click "🔓 Bypass Approval (Dev Only)" button
6. Wait for success toast
7. Click "Get Password" again - retrieves password

### Test Scenario 2: Auto-Approve (existing)
1. Same steps 1-3 as above
2. Click "Get Password" second time immediately
3. Backend auto-approves and issues password in one step

## Error Handling

### Endpoint Returns 403
**Cause:** Not in development mode or bypass flag not set

**Solution:** Check configuration:
```json
"AZURE_FUNCTIONS_ENVIRONMENT": "Development",
"BYPASS_SUPERVISOR_APPROVAL": "true"
```

### Request Not Found
**Cause:** Request ID or user email incorrect

**Solution:** Ensure both values are passed correctly from frontend

### Already Approved
**Cause:** Request status is not `PendingApproval`

**Response:**
```json
{
  "error": "Request is already Approved, cannot approve"
}
```

## Production Safety

The bypass approval feature has multiple layers of protection:

1. **Backend validation:** Returns 403 if not in development mode
2. **Frontend visibility:** Button hidden in production (`environment.production = true`)
3. **Configuration required:** Both `AZURE_FUNCTIONS_ENVIRONMENT=Development` AND `BYPASS_SUPERVISOR_APPROVAL=true` must be set
4. **Audit logging:** All bypass approvals logged with "dev-bypass" identifier

## API Summary

### New Backend Endpoint
```
POST /api/dev/approve
```

### New Frontend Method
```typescript
tickets.devApproveRequest(requestId: string, userEmail: string): Observable<{ok: boolean; message?: string}>
```

### New Component Method
```typescript
bypassApproval(): void
```

## UI Screenshots

### Before Approval
```
┌─────────────────────────────────────────────┐
│ Status  [Ticket abc-123]                    │
├─────────────────────────────────────────────┤
│ ℹ Your supervisor has not yet approved     │
│   the request.                              │
│                                             │
│ [🔓 Bypass Approval (Dev Only)]            │
│ ⚠️ Development feature: Manually approve   │
│   without supervisor                        │
└─────────────────────────────────────────────┘
```

### After Approval (Ready for Password Retrieval)
```
┌─────────────────────────────────────────────┐
│ Get Password                                │
├─────────────────────────────────────────────┤
│ User: user@example.com                      │
│                                             │
│ [Get Password]                              │
│                                             │
│ ✓ Request approved! Now click "Get         │
│   Password" again to retrieve it.           │
└─────────────────────────────────────────────┘
```

## Code Locations

### Backend
- **New File:** `Functions/DevApprovalBypass.cs` - Dev approval endpoint

### Frontend
- **Modified:** `frontend/src/app/core/services/ticket.ts` - Added `devApproveRequest()` method
- **Modified:** `frontend/src/app/features/status/ticket-stepper.ts` - Added bypass logic
- **Modified:** `frontend/src/app/features/status/ticket-stepper.html` - Added bypass button
- **Modified:** `frontend/src/styles.css` - Added warning button style

## Build Status

✅ Backend: Builds successfully with no errors or warnings
✅ Frontend: No linter errors
✅ All changes compile and integrate properly

## Future Enhancements

Possible improvements:
1. Add refresh button to check current status without creating new request
2. Add ability to reject/cancel requests from dev UI
3. Add dev panel showing all pending requests for testing
4. Add simulation of different approval scenarios


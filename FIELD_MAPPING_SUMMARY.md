# PasswordResetRequest Field Mapping

## Overview
This document maps the required ServiceNow fields to the `PasswordResetRequest` model properties.

## Container Architecture
The system uses a two-container architecture:
- **PendingRequests**: Partition key `/UserEmail` - temporary storage before ticket number assigned
- **PasswordResetRequests1**: Partition key `/ServiceNowTicketNumber` - final storage after ticket created

See `TWO_CONTAINER_ARCHITECTURE.md` for detailed information.

## Field Mapping

| ServiceNow Field | Model Property | Type | Description |
|-----------------|----------------|------|-------------|
| `tkt_num` | `ServiceNowTicketNumber` | `string?` | The ticket number assigned by ServiceNow when the incident is created |
| `emp_id` | `EmployeeId` | `string?` | Employee ID from the User record |
| `status` | `Status` | `ResetStatus` (enum) | Current status: PendingApproval, Approved, Completed, Rejected, or Expired |
| `pwd_generated_at` | `PasswordGeneratedAtUtc` | `DateTime?` | UTC timestamp when the password was generated |
| `pwd_expires_at` | `PasswordExpiresAtUtc` | `DateTime?` | UTC timestamp when the password expires (configured via `PASSWORD_EXPIRY_DAYS`, default: 90 days) |

## Implementation Details

### ServiceNowTicketNumber
- **Populated**: When ServiceNow ticket is created successfully
- **Location**: `Functions/ResetRequest.cs` (lines 239-260)
- **Source**: Extracted from ServiceNow API response (`result.number` or `result.sys_id`)
- **Notifier**: `Notifications/ServiceNowApprovalNotifier.cs` (lines 98-121)

### EmployeeId
- **Populated**: From User record when creating a password reset request
- **Location**: `Functions/ResetRequest.cs` (line 213)
- **Source**: `User.EmployeeId` (stored in Cosmos DB Users container)

### Status (Enum)
- **Values**: 
  - `PendingApproval` - Initial state
  - `Approved` - After supervisor/ServiceNow approval
  - `Completed` - Password retrieved by user
  - `Rejected` - Request denied
  - `Expired` - Token or password expired
- **Location**: `Models/PasswordResetRequest.cs` (lines 6-13, 62-64)

### PasswordGeneratedAtUtc
- **Populated**: When password is generated (after approval)
- **Location**: `Functions/ResetRequest.cs` (line 144)
- **Value**: Current UTC timestamp when password generation occurs

### PasswordExpiresAtUtc
- **Populated**: When password is generated (after approval)
- **Location**: `Functions/ResetRequest.cs` (line 145)
- **Value**: `PasswordGeneratedAtUtc + PASSWORD_EXPIRY_DAYS` (default 90 days)
- **Configuration**: Set via `PASSWORD_EXPIRY_DAYS` in `local.settings.json`

## Configuration

Add to `local.settings.json`:
```json
{
  "Values": {
    "PASSWORD_EXPIRY_DAYS": "90"
  }
}
```

## Sample JSON Output

```json
{
  "id": "abc123-def456-ghi789",
  "UserEmail": "user@example.com",
  "EmployeeId": "EMP123",
  "ServiceNowTicketNumber": "INC0010",
  "Status": "Approved",
  "RequestedAtUtc": "2025-10-09T10:30:00Z",
  "PasswordGeneratedAtUtc": "2025-10-09T11:00:00Z",
  "PasswordExpiresAtUtc": "2026-01-07T11:00:00Z",
  "PasswordRetrievalExpiresAtUtc": "2025-10-09T11:10:00Z"
}
```

## Database Schema Updates

### User Model (`Models/User.cs`)
- Added: `EmployeeId` property (line 16-17)

### PasswordResetRequest Model (`Models/PasswordResetRequest.cs`)
- Added: `EmployeeId` property (lines 50-51)
- Added: `ServiceNowTicketNumber` property (lines 59-60)
- Added: `PasswordGeneratedAtUtc` property (lines 91-92)
- Added: `PasswordExpiresAtUtc` property (lines 94-95)

## API Changes

### IApprovalNotifier Interface
- **Changed**: Return type from `Task<bool>` to `Task<(bool Success, string? TicketNumber)>`
- **Location**: `Notifications/IApprovalNotifier.cs` (line 9)
- **Impact**: Allows capturing ServiceNow ticket number from API response

### ServiceNowApprovalNotifier Implementation
- **Updated**: Parses ServiceNow response to extract ticket number
- **Location**: `Notifications/ServiceNowApprovalNotifier.cs` (lines 98-121)
- **Fields Checked**: `result.number` (primary) or `result.sys_id` (fallback)

## Migration Notes

### Existing Records
- Existing `PasswordResetRequest` documents will have `null` values for new fields
- Existing `User` documents will have `null` for `EmployeeId`
- No data migration required; fields are nullable

### New Records
- `EmployeeId`: Populated from User record (may be null if not set)
- `ServiceNowTicketNumber`: Populated when ServiceNow ticket is created
- `PasswordGeneratedAtUtc`: Set when password is generated
- `PasswordExpiresAtUtc`: Set to `PasswordGeneratedAtUtc + 90 days` (configurable)

## Testing

To verify the implementation:

1. Ensure `EmployeeId` is set in User records:
   ```json
   {
     "id": "user@example.com",
     "Email": "user@example.com",
     "EmployeeId": "EMP123",
     "SupervisorEmail": "supervisor@example.com"
   }
   ```

2. Create a password reset request and verify all fields are populated
3. Check ServiceNow ticket creation logs for ticket number
4. Verify password generation timestamps are set correctly

## Build Status

✅ All changes compile successfully with no warnings or errors


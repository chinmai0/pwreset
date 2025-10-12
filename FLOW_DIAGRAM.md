# Password Reset Flow - Visual Diagram

## Complete Three-Step Flow

```
┌─────────────────────────────────────────────────────────────────────────┐
│                              STEP 1                                     │
│                      User Resets Password                               │
│                   → ServiceNow Ticket Raised                            │
└─────────────────────────────────────────────────────────────────────────┘
                                  │
                                  │ User makes initial request
                                  │ POST /api/reset/request
                                  ▼
                    ┌─────────────────────────┐
                    │   ResetRequest.cs       │
                    │   (Lines 183-254)       │
                    └─────────────────────────┘
                                  │
                                  │ Creates reset record
                                  │ Status: PendingApproval
                                  │
                                  ▼
            ┌───────────────────────────────────────┐
            │  ServiceNowApprovalNotifier.cs        │
            │  NotifySupervisorAsync()              │
            │  includePasswordRetrievalLink: FALSE  │
            └───────────────────────────────────────┘
                                  │
                                  │ HTTP POST to ServiceNow
                                  │
                                  ▼
                    ┌─────────────────────────┐
                    │     ServiceNow          │
                    │  Creates Ticket/Incident│
                    └─────────────────────────┘
                                  │
                                  │ ServiceNow sends email
                                  │
                                  ▼
                    ┌─────────────────────────┐
                    │    Supervisor Email     │
                    │  (via ServiceNow)       │
                    │  Contains: Approval     │
                    │            Token        │
                    └─────────────────────────┘

┌─────────────────────────────────────────────────────────────────────────┐
│                              STEP 2                                     │
│                  Supervisor Approves OR Bypass                          │
└─────────────────────────────────────────────────────────────────────────┘
                                  │
                    ┌─────────────┴─────────────┐
                    │                           │
         ┌──────────▼──────────┐    ┌──────────▼──────────┐
         │  Option A:          │    │  Option B:          │
         │  ServiceNow         │    │  Dev Bypass         │
         │  Webhook            │    │  (manual, dev only) │
         └──────────┬──────────┘    └──────────┬──────────┘
                    │                           │
                    │ Supervisor                │ BYPASS_SUPERVISOR_
                    │ approves in               │ APPROVAL=true
                    │ ServiceNow UI             │
                    │                           │
                    ▼                           │
    ┌────────────────────────────┐              │
    │ ServiceNowApprovalCallback │              │
    │ POST /api/servicenow/      │              │
    │       approval             │              │
    └────────────────────────────┘              │
                    │                           │
                    │ Updates status            │ Dev button approves
                    │ to "Approved"             │ via /api/dev/approve
                    │                           │
                    └───────────┬───────────────┘
                                │
                                ▼
                    ┌─────────────────────────┐
                    │  Request Status:        │
                    │  ✅ Approved            │
                    └─────────────────────────┘

┌─────────────────────────────────────────────────────────────────────────┐
│                              STEP 3                                     │
│              User Requests Again → Direct Email                         │
│                  🚫 NO ServiceNow Ticket                                │
└─────────────────────────────────────────────────────────────────────────┘
                                  │
                                  │ User makes second request
                                  │ POST /api/reset/request
                                  │ (same endpoint)
                                  ▼
                    ┌─────────────────────────┐
                    │   ResetRequest.cs       │
                    │   (Lines 124-199)       │
                    └─────────────────────────┘
                                  │
                                  │ Detects: Status == Approved
                                  │
                                  ▼
                    ┌─────────────────────────┐
                    │  Generate Password      │
                    │  Encrypt with AES       │
                    │  Create retrieval link  │
                    └─────────────────────────┘
                                  │
                                  │ Lines 162-195
                                  │
                                  ▼
            ┌───────────────────────────────────────┐
            │  AzureCommunicationEmailService.cs    │
            │  SendPasswordRetrievalLinkAsync()     │
            │                                       │
            │  🚫 NO ServiceNow!                    │
            │  ✅ Direct Email Service              │
            └───────────────────────────────────────┘
                                  │
                    ┌─────────────┴─────────────┐
                    │                           │
         ┌──────────▼──────────┐    ┌──────────▼──────────┐
         │  Azure Comm.        │    │  SendGrid           │
         │  Services           │ OR │  API                │
         │  Email API          │    │                     │
         └──────────┬──────────┘    └──────────┬──────────┘
                    │                           │
                    └───────────┬───────────────┘
                                │
                                │ HTTPS Email Send
                                │
                                ▼
                    ┌─────────────────────────┐
                    │  User's Secondary       │
                    │  Email Inbox            │
                    │  ✉️ Beautiful HTML       │
                    │     Email with Link     │
                    └─────────────────────────┘
                                  │
                                  │ User clicks link
                                  │
                                  ▼
                    ┌─────────────────────────┐
                    │ ResetPasswordRetrieve   │
                    │ GET /api/reset/{id}/    │
                    │           password      │
                    └─────────────────────────┘
                                  │
                                  │ Decrypt password
                                  │ Mark as retrieved
                                  │
                                  ▼
                    ┌─────────────────────────┐
                    │  🔑 Password Returned   │
                    │  (One-time use)         │
                    └─────────────────────────┘
```

---

## Key Differences Between Steps

### Step 1: Initial Request
```
User Request → Database → ServiceNow API → ServiceNow Ticket → Supervisor Email
```
- **ServiceNow:** ✅ YES (creates ticket)
- **Email Source:** ServiceNow's email system
- **Recipient:** Supervisor email
- **Content:** Approval token

### Step 3: Password Delivery
```
User Request → Database → Email Service API → User's Secondary Email
```
- **ServiceNow:** ❌ NO (completely bypassed)
- **Email Source:** Azure Communication Services OR SendGrid
- **Recipient:** User's secondary email
- **Content:** Password retrieval link

---

## Data Flow

```
┌──────────────────────────────────────────────────────────────────┐
│                         Cosmos DB                                │
│                                                                  │
│  PasswordResetRequest {                                          │
│    Id: "guid"                                                    │
│    UserEmail: "user@company.com"                                 │
│    Status: PendingApproval → Approved                            │
│    TokenHash: "hashed-token"                                     │
│    GeneratedPasswordHash: null → "encrypted-password"            │
│    PasswordRetrievalExpiresAtUtc: null → DateTime                │
│    PasswordRetrievedAtUtc: null → DateTime (after click)         │
│    Audit: [                                                      │
│      { "created" },                                              │
│      { "approved_in_servicenow" },                               │
│      { "password_issued_post_approval" },                        │
│      { "password_retrieved" }                                    │
│    ]                                                             │
│  }                                                               │
└──────────────────────────────────────────────────────────────────┘
```

---

## Email Service Selection Logic

```
IF AZURE_COMMUNICATION_EMAIL_ENDPOINT configured
    ├─→ Use Azure Communication Services
    └─→ Send via: https://yourcomm.communication.azure.com

ELSE IF SENDGRID_API_KEY configured
    ├─→ Use SendGrid
    └─→ Send via: https://api.sendgrid.com/v3/mail/send

ELSE
    ├─→ Development Mode
    └─→ Log link to console (for testing only)
```

---

## Security Checkpoints

```
Step 1:
  ✓ Email validated
  ✓ User exists in database
  ✓ Token generated and hashed (PBKDF2)
  ✓ NO password generated yet

Step 2:
  ✓ Approval required (webhook or bypass)
  ✓ Audit trail recorded
  ✓ Still NO password generated

Step 3:
  ✓ Request must be Approved
  ✓ Password generated on-demand
  ✓ Password encrypted (AES-256)
  ✓ Link expires in 10 minutes
  ✓ Email sent to secondary address only
  ✓ Link is one-time use
  ✓ No password in email (link only)

Password Retrieval:
  ✓ Link must not be expired
  ✓ Link must not be already used
  ✓ Password decrypted just-in-time
  ✓ Marked as retrieved immediately
  ✓ Audit trail recorded
```

---

## Configuration Flow

```
local.settings.json (Dev)
    │
    ├─→ ServiceNow Configuration
    │   ├─ SERVICENOW_BASE_URL
    │   ├─ SERVICENOW_USERNAME
    │   ├─ SERVICENOW_PASSWORD
    │   └─ SERVICENOW_TABLE
    │
    └─→ Email Service Configuration
        ├─ Option A: Azure
        │  ├─ AZURE_COMMUNICATION_EMAIL_ENDPOINT
        │  ├─ AZURE_COMMUNICATION_EMAIL_API_KEY
        │  └─ AZURE_COMMUNICATION_EMAIL_FROM
        │
        └─ Option B: SendGrid
           ├─ SENDGRID_API_KEY
           └─ SENDGRID_FROM_EMAIL

Azure App Settings (Production)
    └─→ Same configuration keys
```

---

## Timeline Example

```
10:00 AM - User requests password reset
           └→ ServiceNow ticket created
           └→ Supervisor receives email

10:05 AM - Supervisor approves in ServiceNow
           └→ Webhook updates status to Approved

10:10 AM - User requests again
           └→ Password generated
           └→ Email sent to user's secondary email
           └→ Link expires at 10:20 AM

10:12 AM - User clicks link
           └→ Password retrieved
           └→ Link becomes invalid
```

---

## Error Handling

```
Step 1: Initial Request
  ├─ User not found → 404 Not Found
  ├─ Invalid email → 400 Bad Request
  └─ ServiceNow fails → Log error, continue

Step 2: Approval
  ├─ Request not found → 404 Not Found
  ├─ Already approved → 409 Conflict
  └─ Not pending → 409 Conflict

Step 3: Password Request
  ├─ Request not found → 404 Not Found
  ├─ Not approved yet → 409 Conflict
  ├─ No secondary email → Log warning
  └─ Email send fails → Log error, return success

Password Retrieval:
  ├─ Request not found → 404 Not Found
  ├─ No password → 400 Bad Request
  ├─ Link expired → 410 Gone
  └─ Already retrieved → 410 Gone
```

---

## Monitoring Points

```
Application Insights Queries:

// Successful password emails sent
traces
| where message contains "Password retrieval email sent"
| project timestamp, customDimensions.SecondaryEmail, customDimensions.RequestId

// Failed email sends
traces
| where message contains "email_send_failed"
| project timestamp, customDimensions.RequestId, customDimensions.SecondaryEmail

// ServiceNow tickets created
traces
| where message contains "ServiceNow ticket created"
| project timestamp, customDimensions.RequestId

// Approval flow
traces
| where message contains "approved"
| project timestamp, customDimensions.RequestId, message
```



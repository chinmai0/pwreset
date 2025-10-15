# Backend Low-Level Design (LLD) — Password Reset System

Authoritative backend design details for the Azure Functions (.NET 8 isolated) service. Emphasis on endpoints, data flows, storage patterns, security controls, error handling, and integration contracts. This complements the high-level architecture and diagrams referenced below.

## 1. Scope and References

- Scope: Backend only — Azure Functions, data access, integrations, security, and runtime config.
- Diagram references (see repo):
  - System Architecture: `diagrams/01_SYSTEM_ARCHITECTURE.md`
  - Business Process Flow: `diagrams/02_BUSINESS_PROCESS_FLOW.md`
  - Data Model: `diagrams/03_DATA_MODEL.md`
  - Security Architecture: `diagrams/04_SECURITY_ARCHITECTURE.md`
  - Deployment/Integration: `diagrams/05_DEPLOYMENT_INTEGRATION.md`
  - Two-Step Flow: `TWO_STEP_FLOW_GUIDE.md`

## 2. Runtime Composition

- Host bootstrap: `Program.cs`
  - Adds Application Insights telemetry.
  - Registers DI services:
    - Data: `ICosmosFactory → CosmosFactory`, `IUsersStore → UsersStore`, `IResetsStore → ResetsStore`.
    - Security: `ITokenHasher → Pbkdf2TokenHasher`, `IPasswordGenerator → SecurePasswordGenerator`, `IPasswordEncryptor → AesPasswordEncryptor`.
    - Integrations: `IApprovalNotifier → ServiceNowApprovalNotifier`, `IEmailService → AzureCommunicationEmailService`, `IHttpClientFactory`.
  - `builder.ConfigureFunctionsWebApplication()` and `AddFunctionsWorkerDefaults()`.

## 3. Configuration (Environment Variables)

- Cosmos: `COSMOS_CONNECTION_STRING`, `COSMOS_DB`, `COSMOS_USERS_CONTAINER`, `COSMOS_RESETS_PENDING_CONTAINER`, `COSMOS_RESETS_CONTAINER`.
- Flow TTLs: `TOKEN_TTL_MINUTES` (default 30), `PASSWORD_TTL_MINUTES` (default 10), `PASSWORD_EXPIRY_DAYS` (default 90).
- Environment/flags: `AZURE_FUNCTIONS_ENVIRONMENT` (Development|Production), `BYPASS_SUPERVISOR_APPROVAL` (true|false).
- URLs: `FUNCTION_APP_BASE_URL` (backend origin), `FRONTEND_BASE_URL` (used by approval notification email).
- Email (optional): ACS `AZURE_COMMUNICATION_EMAIL_ENDPOINT`, `AZURE_COMMUNICATION_EMAIL_API_KEY`, `AZURE_COMMUNICATION_EMAIL_FROM` OR SendGrid `SENDGRID_API_KEY`, `SENDGRID_FROM_EMAIL`.
- ServiceNow (production path): `SERVICENOW_BASE_URL`, `SERVICENOW_USERNAME`/`SERVICENOW_PASSWORD` or `SERVICENOW_BEARER_TOKEN`, `SERVICENOW_TABLE`.
- Speech (optional): `SPEECH_KEY`, `SPEECH_REGION`.
- Crypto: `PASSWORD_ENCRYPTION_KEY` (Base64, 32 bytes for AES-256-GCM).

## 4. Data Storage

- Cosmos DB database: `PasswordResetDB`.
- Containers and partition keys:
  - `Users` — PK: `/Email`; `id` = Email.
  - `PendingRequests` — PK: `/UserEmail` (pre-ticket phase).
  - `PasswordResetRequests1` — PK: `/ServiceNowTicketNumber` (post-ticket main container).
- Migration pattern: create in pending → after ticket creation, set `ServiceNowTicketNumber` → move to main via `MoveToMainContainerAsync`.
- Key queries:
  - Read user: `ReadItemAsync<User>(email, PartitionKey(email))`.
  - Latest pending for user: `SELECT TOP 1 * WHERE c.UserEmail=@email ORDER BY c.RequestedAtUtc DESC` (partitioned).
  - Latest in main for user: cross-partition `SELECT TOP 1 * WHERE c.UserEmail=@email ORDER BY c.RequestedAtUtc DESC`.
  - Get by id (main): cross-partition `SELECT * WHERE c.id=@id`.
  - Get by ticket number (main): partitioned `SELECT TOP 1 * WHERE c.ServiceNowTicketNumber=@ticket`.

## 5. Core Entities

- `User` (Cosmos `Users`):
  - `id` (Email), `Email`, `EmployeeId?`, `SupervisorEmail`, `SecondaryEmail?`, `Department?`, `FirstName?`, `LastName?`.
- `PasswordResetRequest`:
  - Identity: `Id` (GUID), `UserEmail`, `RequestedBy`, `RequestedAtUtc`, `ServiceNowTicketNumber?`.
  - Status: `Status` ∈ {PendingApproval, Approved, Completed, Rejected, Expired}.
  - Approval token: `TokenHash` (PBKDF2), `TokenExpiresAtUtc`.
  - Audit: `Audit[]` of `{ TsUtc, Who, What }`.
  - Idempotency: `IdempotencyKey?` (optional header pass-through).
  - One-time password lifecycle:
    - `GeneratedPasswordHash?` (AES-256-GCM encrypted plaintext),
    - `PasswordGeneratedAtUtc?`, `PasswordExpiresAtUtc?`,
    - `PasswordRetrievalExpiresAtUtc?`, `PasswordRetrievedAtUtc?`, `PasswordRetrievedFromIp?`.

## 6. Endpoints (HTTP Functions)

### 6.1 POST /api/reset/request — Create/Advance Request

- Function: `ResetRequest`
- Auth: Anonymous (inputs validated)
- Request body:
  - `{ "userEmail": "user@example.com" }`
- Behavior:
  1) Validate email format and existence in `Users` (PK `/Email`).
  2) Idempotency (optional): header `Idempotency-Key` ≤ 100 chars stored into `IdempotencyKey`.
  3) Check for latest existing request:
     - Prefer `PendingRequests`; else search main container cross-partition.
  4) If latest `Status == PendingApproval`: return `409 Conflict { "error": "Request not approved yet" }`.
  5) If latest `Status == Approved`:
     - If retrieval link active (not retrieved and within TTL): return `409 Conflict { "error": "Password retrieval link already issued" }`.
     - If retrieval link expired and not retrieved: mark `Expired`, persist (handles container mismatch fallback), return `409 Conflict` guiding to submit anew.
     - Otherwise, issue new password: generate 16-char strong password → encrypt → set TTLs → persist (Replace* with NotFound fallback to main) → compute retrieval URL as `${FUNCTION_APP_BASE_URL}/api/reset/{Id}/password` → email direct to secondary email (if present) via `IEmailService` → return `201 Created { id, status, passwordRetrievalExpiresAtUtc }`.
  6) If no prior request (new request):
     - Generate approval token (random bytes → Base64Url) and hash with PBKDF2.
     - Create `PasswordResetRequest` in `PendingRequests` with `Status=PendingApproval` and `TokenExpiresAtUtc`.
     - Notify supervisor via ServiceNow: `_notifier.NotifySupervisorAsync(..., includePasswordRetrievalLink=false)`.
       - If a ticket number is returned, set `ServiceNowTicketNumber` and move to main container.
     - In Development: log raw token and retrieval URL for testing.
     - Return `201 Created { id, status, expiresAtUtc, rawToken? }` (token only in Development).
- Responses: 201, 400, 404 (user not found), 409 (blocked conditions).
- Side-effects: Cosmos writes (pending/main), ServiceNow REST call, optional email send, telemetry logs.

### 6.2 GET /api/reset/{id}/status — Check Status

- Function: `ResetStatus`
- Auth: Anonymous
- Behavior: Cross-partition lookup by `id` in main; return `200 OK { id, status, requestedAtUtc, expiresAtUtc, passwordRetrievalExpiresAtUtc }` or 404.

### 6.3 GET /api/reset/{id}/password — One-Time Retrieval

- Function: `ResetPasswordRetrieve`
- Auth: Anonymous
- Preconditions:
  - Document exists; password generated (`GeneratedPasswordHash` present).
  - Retrieval link within TTL; not previously retrieved.
- Steps:
  - Decrypt password using AES-256-GCM (`AesPasswordEncryptor` with `PASSWORD_ENCRYPTION_KEY`).
  - Mark as retrieved FIRST, set `PasswordRetrievedAtUtc`, `PasswordRetrievedFromIp`, `Status=Completed`, append audit.
  - Persist to main container, then return `200 OK { password }`.
- Responses: `200`, `400` (no password yet), `404`, `410` (expired or already retrieved), `500` (decrypt error).
- Headers: `Cache-Control: no-store, no-cache, must-revalidate, private`, `Pragma: no-cache`, `X-Content-Type-Options: nosniff`.

### 6.4 POST /api/servicenow/approval?code=... — Apply Approval

- Function: `ServiceNowApprovalCallback`
- Auth: Function key required (query `code` or header).
- Request body: `{ requestId, approved: true|false, approverEmail? }`.
- Behavior:
  - Find document (main container, cross-partition by id); if not found → 404 (pending container approval is not supported here until ticket is assigned).
  - If `Status != PendingApproval` → `409 Conflict`.
  - If token expired (`now > TokenExpiresAtUtc`) → mark `Expired`, persist, return `409`.
  - Else set `Approved`, capture `ApprovedAtUtc` and `ApproverIp` (from X-Forwarded-For/X-Real-IP), append audit, persist, return `200 OK { id, status }`.

### 6.5 POST /api/dev/approve — Dev Bypass

- Function: `DevApprovalBypass`
- Auth: Anonymous but gated: only when `AZURE_FUNCTIONS_ENVIRONMENT=Development` AND `BYPASS_SUPERVISOR_APPROVAL=true`.
- Request: `{ requestId, userEmail }`.
- Behavior: Locate doc (pending by `(id,userEmail)` or main by id); enforce token expiry; set `Approved`, fill approver ip, append audit; update in the correct container; return `200 OK`.

### 6.6 GET /api/speech-token — Optional Speech Token

- Function: `SpeechTokenGet`
- Auth: Anonymous
- Behavior: Proxy to Azure Cognitive Services STS to issue a speech token using `SPEECH_KEY`/`SPEECH_REGION`.

## 7. Data Access Layer

- `CosmosFactory`: binds Cosmos client in Gateway mode (firewall-friendly), resolves containers by name from config.
- `UsersStore`:
  - `GetByEmailAsync(email)`: `ReadItemAsync` using PK `/Email` (id = email). Returns null on 404.
- `ResetsStore`:
  - Pending ops (PK `/UserEmail`): `CreatePendingAsync`, `GetPendingByIdAsync(id,email)`, `ReplacePendingAsync`, `GetLatestPendingForUserAsync(email)`, `DeletePendingAsync`.
  - Main ops (PK `/ServiceNowTicketNumber`): `CreateAsync`, `GetByIdAsync(id,ticket)`, `ReplaceAsync`, `GetByIdAsync(id)` [cross-partition], `GetByTicketNumberAsync`, `GetLatestForUserInMainAsync(email)`.
  - Migration: `MoveToMainContainerAsync` — create in main, delete from pending (404-safe).
  - Container mismatch fallback: write `Replace*` with NotFound catch → re-fetch by id and retry into the main container.

## 8. Security Controls

- Token hashing: `Pbkdf2TokenHasher`
  - PBKDF2-SHA256 with 100,000 iterations, 16-byte salt, 32-byte key.
  - Format: `PBKDF2:<iterations>:<saltBase64>:<hashBase64>`.
- Password encryption: `AesPasswordEncryptor`
  - AES-256-GCM with 12-byte nonce and 16-byte tag; key from `PASSWORD_ENCRYPTION_KEY` (32 bytes Base64).
  - Format: `AES256:<nonce_b64>:<cipher_b64>:<tag_b64>`.
- Password generation: `SecurePasswordGenerator`
  - Ensures at least one upper, lower, digit, special; then shuffles; default length 16.
- One-time semantics & TTLs:
  - Retrieval guarded by `PasswordRetrievalExpiresAtUtc`, `PasswordRetrievedAtUtc` and status update to `Completed`.
- Headers on retrieval response prevent caching.
- Secrets should be provided via environment or Key Vault; never logged in production.

## 9. Integrations

- ServiceNow (incident creation): `ServiceNowApprovalNotifier`
  - Auth: Basic (username/password) or Bearer.
  - Endpoint: `POST {SERVICENOW_BASE_URL}/api/now/table/{SERVICENOW_TABLE}`.
  - Payload fields align with `Notifications/SERVICENOW_PAYLOAD.json`.
  - Attempts to parse `result.number` or `result.sys_id` as ticket number.
  - Short timeouts; errors are logged but non-blocking to main flow.
- Email (approval notification with retrieval link): `AzureCommunicationEmailService`
  - Uses ACS (API key or HMAC) or SendGrid. If neither configured, logs retrieval link (dev) and returns true.
  - Constructs email with plain text and HTML including expiry minutes.
- Speech: `SpeechTokenGet` uses `IHttpClientFactory` to call Azure STS.

## 10. Error Handling & Status Codes

- 400 Bad Request: invalid JSON/body fields, invalid email, missing fields, no password available yet.
- 404 Not Found: user or reset request not found.
- 409 Conflict: request blocked by state (pending approval, retrieval link already issued, token expired and marked expired).
- 410 Gone: retrieval already used or retrieval link expired.
- 500 Internal Server Error: encryption/decryption failure, upstream errors surfaced as generic messages; details logged.
- Logging: informative events (e.g., `reset_request_created`, `password_issued_post_approval`, `password_retrieved`, `servicenow_*`).

## 11. Concurrency, Idempotency, and Consistency

- Idempotency: optional `Idempotency-Key` header stored on document; no global dedup store — treat as informative.
- Race conditions on retrieval: document is updated to `Completed` and `PasswordRetrievedAtUtc` BEFORE returning password to prevent reuse.
- Container migration races: `Replace*` NotFound fallback logic re-fetches by id and updates in the correct container.
- Cross-partition reads: used sparingly (e.g., `GetByIdAsync(id)`), with partitioned queries preferred where possible.

## 12. Observability

- Application Insights Worker telemetry enabled by default.
- Key logs include creation, approval application, link issuance, retrieval, and error paths.
- See `TWO_STEP_FLOW_GUIDE.md` for KQL examples.

## 13. Operational Notes

- Development mode (`AZURE_FUNCTIONS_ENVIRONMENT=Development`):
  - Logs raw approval token and retrieval URL in `ResetRequest` for convenience.
  - Enables dev bypass endpoint when `BYPASS_SUPERVISOR_APPROVAL=true`.
- Email service optional in dev: if not configured, retrieval link is logged and method returns success to continue flow.
- ServiceNow failures are non-blocking; document remains usable and can be progressed.

## 14. Test Cases (Backend)

- Create → PendingApproval → 201 (no retrieval link).
- Second call before approval → 409 "not approved yet".
- Apply approval via callback → 200 Approved.
- Second call after approval → issues password and retrieval link → 201 with retrieval expiry.
- Retrieve once → 200 with password, subsequent attempt → 410.
- Retrieval expired (no prior retrieval) → 410; subsequent create allowed.
- Dev bypass flow: approve via `/api/dev/approve` under flags; then issue and retrieve.

## 15. Known Limitations & Future Enhancements

- Approval callback currently expects the document to exist in the main container (after ticket assignment). Handling approval while still in pending could be extended.
- Optional stronger idempotency (e.g., store dedup keys) could be added for create flows.
- Consider adding retry policies/backoff for ServiceNow/email clients.
- Add Cosmos container TTLs for auto-cleanup of stale pending documents if desired.

---

This LLD is sufficient to re-implement the backend behavior, data access patterns, and security measures without accessing the repository. It references existing diagrams by name for system-level visuals.

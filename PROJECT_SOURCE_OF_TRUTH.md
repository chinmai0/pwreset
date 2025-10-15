# Project Source of Truth — Password Reset (Two-Step, Azure Functions + Angular)

This document is the authoritative reference to rebuild, run, test, and deploy the project end-to-end without looking elsewhere. It consolidates architecture, configuration, APIs, data models, environment variables, and operational steps.

## 1) Overview

- Purpose: A secure, two-step password reset system where a user requests a reset, a supervisor approves (via ServiceNow), and the user retrieves a one-time password via a short-lived link.
- Backend: Azure Functions (.NET 8, isolated worker v4) with Cosmos DB, ServiceNow integration, optional email (Azure Communication Services or SendGrid), optional Azure Speech token endpoint.
- Frontend: Angular 20 SPA guiding users through request, status, and one-time password retrieval.
- Data: Cosmos DB with two containers for resets (pending vs. main) and one container for users.

## 2) Tech Stack and Versions

- .NET SDK: 8.x
- Azure Functions Core Tools: v4
- Azure Functions Worker: `Microsoft.Azure.Functions.Worker 2.0.0`
- Cosmos SDK: `Microsoft.Azure.Cosmos 3.*`
- App Insights Worker: `Microsoft.ApplicationInsights.WorkerService 2.23.0`
- Angular: 20.x (@angular/cli ~20.3)
- RxJS: 7.8
- Zone.js: ~0.15
- TypeScript: ~5.9

## 3) Repository Layout (high-level)

```
pwreset0/
├── Program.cs                        # DI + Functions host bootstrap
├── pwreset0.csproj                   # .NET project
├── Functions/                        # HTTP endpoints (Azure Functions)
│   ├── ResetRequest.cs               # POST  /api/reset/request
│   ├── ResetStatus.cs                # GET   /api/reset/{id}/status
│   ├── ResetPasswordRetrieve.cs      # GET   /api/reset/{id}/password
│   ├── ServiceNowApprovalCallback.cs # POST  /api/servicenow/approval (Function key)
│   ├── UsersGet.cs                   # GET   /api/users/{email}
│   ├── DevApprovalBypass.cs          # POST  /api/dev/approve (Dev-only)
│   └── SpeechTokenGet.cs             # GET   /api/speech-token
├── Data/
│   ├── ICosmosFactory.cs
│   ├── CosmosFactory.cs              # binds to containers via config
│   ├── IUsersStore.cs
│   ├── UsersStore.cs                 # reads by Email (PK)
│   ├── IResetsStore.cs
│   └── ResetsStore.cs                # pending/main containers, queries, migration
├── Models/
│   ├── User.cs
│   └── PasswordResetRequest.cs       # audit, statuses, TTL, retrieval fields
├── Security/
│   ├── ITokenHasher.cs, Pbkdf2TokenHasher.cs
│   ├── IPasswordEncryptor.cs, AesPasswordEncryptor.cs (AES-256-GCM)
│   ├── IPasswordGenerator.cs, SecurePasswordGenerator.cs
├── Notifications/
│   ├── IApprovalNotifier.cs, ServiceNowApprovalNotifier.cs
│   ├── IEmailService.cs, AzureCommunicationEmailService.cs (ACS/SendGrid)
│   └── SERVICENOW_PAYLOAD.json
├── frontend/                         # Angular app (routes: request, status, retrieve/:id)
│   ├── src/app/app.routes.ts
│   ├── src/environments/{environment.ts, environment.prod.ts}
│   ├── proxy.conf.json
│   └── package.json, angular.json
└── backend/ (optional dev Flask server for speech/validation; not required)
```

## 4) Data Model and Storage

Cosmos DB database: `PasswordResetDB`

- Container: `Users`
  - Partition key: `/Email`
  - `id` = Email
  - Sample user document:
    ```json
    {
      "id": "user@example.com",
      "Email": "user@example.com",
      "EmployeeId": "E12345",
      "SupervisorEmail": "manager@example.com",
      "SecondaryEmail": "user.secondary@example.com",
      "Department": "IT",
      "FirstName": "Alex",
      "LastName": "Doe"
    }
    ```

- Container: `PendingRequests`
  - Partition key: `/UserEmail`
  - Holds requests before a ServiceNow ticket number exists.

- Container: `PasswordResetRequests1` (main)
  - Partition key: `/ServiceNowTicketNumber`
  - Holds approved/active requests after ticket creation/migration.

Core entity: `PasswordResetRequest` fields (non-exhaustive highlights)

- `Id` (GUID, string), `UserEmail`, `RequestedAtUtc`, `Status` ∈ {PendingApproval, Approved, Completed, Rejected, Expired}
- `TokenHash`, `TokenExpiresAtUtc` (approval token, PBKDF2 hash)
- `ServiceNowTicketNumber` (partition key in main container)
- `Approval` (supervisor email, approved time, approver IP)
- `Audit` list (timestamp, who, what)
- One-time password delivery lifecycle:
  - `GeneratedPasswordHash` (encrypted with AES-256-GCM)
  - `PasswordGeneratedAtUtc`, `PasswordExpiresAtUtc` (real system password expiry)
  - `PasswordRetrievalExpiresAtUtc` (short TTL, e.g., 10 minutes)
  - `PasswordRetrievedAtUtc`, `PasswordRetrievedFromIp`

## 5) Runtime Configuration (Environment Variables)

Set via `local.settings.json` (local) or Function App Application Settings (cloud). Do not commit secrets.

Required (grouped):

- Azure Functions/Cosmos
  - `FUNCTIONS_WORKER_RUNTIME=dotnet-isolated`
  - `COSMOS_CONNECTION_STRING=<cosmos-connection-string>`
  - `COSMOS_DB=PasswordResetDB`
  - `COSMOS_USERS_CONTAINER=Users`
  - `COSMOS_RESETS_PENDING_CONTAINER=PendingRequests`
  - `COSMOS_RESETS_CONTAINER=PasswordResetRequests1`

- Flow timing
  - `TOKEN_TTL_MINUTES=30` (approval token)
  - `PASSWORD_TTL_MINUTES=10` (password retrieval link TTL)
  - `PASSWORD_EXPIRY_DAYS=90` (actual temporary password expiry policy)

- Security/crypto
  - `PASSWORD_ENCRYPTION_KEY=<base64 32 bytes>` (AES-256-GCM key)
  - Generate with PowerShell: `[Convert]::ToBase64String((1..32 | % { Get-Random -Minimum 0 -Maximum 256 }))`

- Environment flags
  - `AZURE_FUNCTIONS_ENVIRONMENT=Development|Production`
  - `BYPASS_SUPERVISOR_APPROVAL=true|false` (dev-only bypass endpoint)

- URLs
  - `FUNCTION_APP_BASE_URL` (e.g., `http://localhost:7071` or deployed URL; used to construct retrieval links)
  - `FRONTEND_BASE_URL` (used by `SendApprovalNotification` to create `https://frontend/retrieve/{id}` links)

- ServiceNow (optional in dev; required for production flow)
  - `SERVICENOW_BASE_URL=https://<instance>.service-now.com/`
  - `SERVICENOW_USERNAME` and `SERVICENOW_PASSWORD` or `SERVICENOW_BEARER_TOKEN`
  - `SERVICENOW_TABLE=u_tt_pwd_rst_req` (or your table)

- Email service (optional; logs links in dev if unset)
  - Azure Communication Services: `AZURE_COMMUNICATION_EMAIL_ENDPOINT`, `AZURE_COMMUNICATION_EMAIL_API_KEY`, `AZURE_COMMUNICATION_EMAIL_FROM`
  - OR SendGrid: `SENDGRID_API_KEY`, `SENDGRID_FROM_EMAIL`

- Azure Speech (optional)
  - `SPEECH_KEY`, `SPEECH_REGION` (used by `SpeechTokenGet`)

Minimal local template (`local.settings.json` — redact secrets):

```json
{
  "IsEncrypted": false,
  "Values": {
    "AzureWebJobsStorage": "UseDevelopmentStorage=true",
    "FUNCTIONS_WORKER_RUNTIME": "dotnet-isolated",

    "COSMOS_CONNECTION_STRING": "<REDACTED>",
    "COSMOS_DB": "PasswordResetDB",
    "COSMOS_USERS_CONTAINER": "Users",
    "COSMOS_RESETS_PENDING_CONTAINER": "PendingRequests",
    "COSMOS_RESETS_CONTAINER": "PasswordResetRequests1",

    "TOKEN_TTL_MINUTES": "30",
    "PASSWORD_TTL_MINUTES": "10",
    "PASSWORD_EXPIRY_DAYS": "90",
    "PASSWORD_ENCRYPTION_KEY": "<BASE64_32_BYTES>",

    "AZURE_FUNCTIONS_ENVIRONMENT": "Development",
    "BYPASS_SUPERVISOR_APPROVAL": "false",
    "FUNCTION_APP_BASE_URL": "http://localhost:7071",
    "FRONTEND_BASE_URL": "http://localhost:4200",

    "SERVICENOW_BASE_URL": "https://<instance>.service-now.com/",
    "SERVICENOW_USERNAME": "<user>",
    "SERVICENOW_PASSWORD": "<password>",
    "SERVICENOW_TABLE": "u_tt_pwd_rst_req",

    "AZURE_COMMUNICATION_EMAIL_ENDPOINT": "",
    "AZURE_COMMUNICATION_EMAIL_API_KEY": "",
    "AZURE_COMMUNICATION_EMAIL_FROM": "",

    "SENDGRID_API_KEY": "",
    "SENDGRID_FROM_EMAIL": "",

    "SPEECH_KEY": "",
    "SPEECH_REGION": "eastus"
  }
}
```

## 6) Backend — Functions (HTTP Endpoints)

- POST `/api/reset/request` → `ResetRequest`
  - Body: `{ "userEmail": "user@example.com" }`
  - First call: creates request (PendingApproval), creates ServiceNow incident; returns 201 + token expiry.
  - Second call (after approval): generates encrypted password and issues short-lived retrieval link; also emails secondary address if configured.

- GET `/api/reset/{id}/status` → `ResetStatus`
  - Returns `{ id, status, requestedAtUtc, expiresAtUtc, passwordRetrievalExpiresAtUtc }`.

- GET `/api/reset/{id}/password` → `ResetPasswordRetrieve`
  - One-time password retrieval; marks request Completed and prevents reuse; returns `{ password }`.

- POST `/api/servicenow/approval?code=<function-key>` → `ServiceNowApprovalCallback`
  - Body: `{ requestId, approved: true|false, approverEmail }`.
  - Requires Function key (set in Azure) for security.

- POST `/api/dev/approve` → `DevApprovalBypass` (Development only)
  - Body: `{ requestId, userEmail }`; gated by `AZURE_FUNCTIONS_ENVIRONMENT=Development` and `BYPASS_SUPERVISOR_APPROVAL=true`.

- GET `/api/speech-token` → `SpeechTokenGet` (optional)
  - Proxies Azure Speech STS token creation using `SPEECH_KEY`/`SPEECH_REGION`.

Security highlights:
- No plaintext tokens stored; approval token stored as PBKDF2 hash.
- One-time password encrypted at rest using AES-256-GCM with app-configured key.
- Retrieval endpoint enforces expiry, one-time semantics, and writes audit trail with caller IP.

## 7) Frontend — Angular App

Routes (`src/app/app.routes.ts`):

- `/` → Landing
- `/request` → Voice/email capture and confirmation
- `/status` → Status stepper (requires email in state)
- `/status/success` → Success panel
- `/retrieve/:id` → One-time password retrieval screen (calls backend `GET /api/reset/{id}/password`)

Environment:
- `environment.ts` (dev): `apiBase='/api'` used with dev proxy; speech flags and durations set.
- `environment.prod.ts`: `apiBase` points to deployed Function App URL.

Developer proxy (`frontend/proxy.conf.json`):
- Proxies `/api` to a Function App host (adjust as needed for local vs. remote).

Key dev dependency versions are pinned in `frontend/package.json`.

## 8) Build & Run (Local)

Prerequisites:
- .NET 8 SDK, Azure Functions Core Tools v4, Node 20+, npm 10+, Azure Cosmos DB account (or emulator), Angular CLI (optional).

Backend (Functions):
1. Configure `local.settings.json` with your values (see template).
2. Restore/build: `dotnet restore && dotnet build` (from repo root).
3. Start Functions host: `func start` (from repo root).
   - Default HTTP worker port: 7071

Seed test user:
- Insert a user into `Users` container (sample JSON above). Ensure `id == Email` and PK `/Email`.

Frontend (Angular):
1. `cd frontend`
2. `npm ci`
3. `npm start` → runs at `http://localhost:4200` and proxies `/api` to the Function host.

End-to-end test (Dev bypass quickest):
1. Set `AZURE_FUNCTIONS_ENVIRONMENT=Development` and `BYPASS_SUPERVISOR_APPROVAL=true`.
2. Create request (UI or API): `POST http://localhost:7071/api/reset/request` with `{ "userEmail": "user@example.com" }`.
3. Approve (dev): `POST http://localhost:7071/api/dev/approve` with `{ "requestId": "<id>", "userEmail": "user@example.com" }`.
4. Call `POST /api/reset/request` again to issue password.
5. Retrieve once at `GET /api/reset/{id}/password` or via frontend `/retrieve/{id}`.

Normal flow (without bypass):
1. Supervisor approves in ServiceNow; configure a BR/Flow to call `POST /api/servicenow/approval?code=<key>` with `{ requestId, approved, approverEmail }`.
2. Second request issues password and sends retrieval link via email if configured.

Note: Alternatively, a simple Flask server exists in `backend/` for speech token/validation during early prototyping. Production uses the Functions endpoints.

## 9) Deployment (Azure)

1. Create Azure resources: Function App (.NET isolated), Application Insights, Cosmos DB (db + containers), optionally ACS/SendGrid.
2. Configure app settings (redacted values replaced by real secrets):
   - `COSMOS_*`, `PASSWORD_ENCRYPTION_KEY`, `PASSWORD_TTL_MINUTES`, `TOKEN_TTL_MINUTES`, `FUNCTION_APP_BASE_URL`.
   - `SERVICENOW_*` for production flow and function key for `ServiceNowApprovalCallback`.
   - Email service provider variables if sending emails.
3. Deploy Functions (e.g., via Azure DevOps/GitHub Actions or `func azure functionapp publish <app-name>`).
4. Retrieve function key for `ServiceNowApprovalCallback`:
   - `az functionapp function keys list -g <rg> -n <app> --function-name ServiceNowApprovalCallback --query default -o tsv`
5. Configure ServiceNow outbound call with that key.
6. Build/deploy Angular frontend; set `environment.prod.ts` `apiBase` to the Function App base URL or serve behind the same domain and use `/api` path.

## 10) Testing & Scripts

- PowerShell scripts: `test-flow3.ps1` (end-to-end), `delete-reset-request.ps1` (cleanup a reset document).
- Manual API tests (local URLs):
  - `POST http://localhost:7071/api/reset/request` → create/advance
  - `GET  http://localhost:7071/api/reset/{id}/status` → check state
  - `GET  http://localhost:7071/api/reset/{id}/password` → retrieve once
  - `POST http://localhost:7071/api/servicenow/approval?code=<key>` → simulate approval

## 11) Security Notes

- Store only hashed approval tokens (PBKDF2). Never log raw tokens in production.
- Encrypt one-time passwords at rest with AES-256-GCM. Manage `PASSWORD_ENCRYPTION_KEY` in Key Vault in production.
- One-time retrieval semantics enforced server-side; includes audit with IP and timestamp.
- Do not include password retrieval link in initial ServiceNow ticket; only after approval and when generating.

## 12) Diagrams and Internal Docs

See `diagrams/` and project docs:
- `TWO_STEP_FLOW_GUIDE.md`, `SERVICENOW_SETUP_GUIDE.md`, `FRONTEND_SETUP_GUIDE_ANGULAR.md`, `FRONTEND_INTEGRATION_GUIDE.md`, `SECURITY_FIX_SUMMARY.md`, and others for deeper dives.

## 13) Troubleshooting Quick Reference

- 500 Internal Server Error (decrypt): verify `PASSWORD_ENCRYPTION_KEY` is valid Base64 for 32 bytes.
- 404 on user: ensure `Users` container seeded; `id == Email` and PK `/Email`.
- 409 Conflict: an active/approved request may exist; wait for expiry or clean up doc.
- Email not sent: if ACS/SendGrid not configured, dev logs will show the retrieval link.
- ServiceNow callback failing: confirm Function key and URL correctness; check logs.

## 14) Licensing and Ownership

This is part of the VoiceReset password reset system. Keep secrets out of source control. Configure all secrets via environment or Azure App Settings/Key Vault.



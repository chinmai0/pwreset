# Project Snapshot — Everything You Need to Reproduce the Backend (MVP → v0.1)

Below is a complete, **portable spec** of what we built: infrastructure, config, data models, endpoints, code layout, packages, deployment, tests, and common pitfalls. If you follow this, you’ll reproduce the same system accurately in a fresh environment.

---

# 1) Azure Resources (SEA region)

- **Region**: `southeastasia`
    
- **Resource group**: `rg-voice-reset-sea-dev`
    
- **Storage account**: `stvoicesvcsea01` (Standard_LRS, StorageV2)
    
- **Application Insights**: `appi-voice-reset-sea-dev` (linked)
    
- **Function App**: `fa-voice-reset-sea-dev`
    
    - **OS/Plan**: Linux, **Consumption (v4)**
        
    - **Runtime**: **.NET 8 (Isolated), C#**
        
    - **Base URL**: `https://fa-voice-reset-sea-dev.azurewebsites.net`
        
- **CORS allowed origins**:
    
    - `http://localhost:5173`
        
    - `http://localhost:3000`
        
    - `https://<your-static-web-app>.azurestaticapps.net` (replace later)
        

---

# 2) Cosmos DB (SQL API)

- **Account**: `passwordreset-cosmos` (serverless)
    
- **Database**: `PasswordResetDB`
    
- **Containers**
    
    1. `Users` — **partition key**: `/Email`
        
    2. `PendingRequests` — **partition key**: `/UserEmail` (temporary storage before ticket number assigned)
        
    3. `PasswordResetRequests1` — **partition key**: `/ServiceNowTicketNumber` (final storage after ticket created)
        
- **Seed example (Users)**
    
    ```json
    {
      "id": "john.smith@company.com",
      "Email": "john.smith@company.com",
      "SupervisorEmail": "jane.doe@company.com",
      "Department": "Engineering",
      "FirstName": "John",
      "LastName": "Smith"
    }
    ```
    

---

# 3) Function App — App Settings

Add these in **Function App → Configuration → Application settings**:

- `COSMOS_CONNECTION_STRING` = (from `az cosmosdb keys list … --type connection-strings`)
    
- `COSMOS_DB` = `PasswordResetDB`
    
- `COSMOS_USERS_CONTAINER` = `Users`
    
- `COSMOS_RESETS_PENDING_CONTAINER` = `PendingRequests`
    
- `COSMOS_RESETS_CONTAINER` = `PasswordResetRequests1`
    
- `TOKEN_TTL_MINUTES` = `30`
    
- `AZURE_FUNCTIONS_ENVIRONMENT` = `Development` (switch to `Production` later)
    

**Local dev** (`local.settings.json`) must also include:

- `AzureWebJobsStorage` = **real** storage connection string _or_ `UseDevelopmentStorage=true` (with Azurite running)
    
- `FUNCTIONS_WORKER_RUNTIME` = `dotnet-isolated`
    

---

# 4) Endpoints (HTTP Functions)

All **AuthorizationLevel.Function** in Azure (you’ll call with `?code=<function-key>`). During local dev, you can temporarily switch to `Anonymous`.

|Function Name|Method & Route|Purpose|
|---|---|---|
|**Healthz**|`GET /api/healthz`|Simple health check (returns `{"status":"ok"}`)|
|**ResetRequest**|`POST /api/reset/request`|Create password reset request; stores **hash** of token; returns `{id,status,expiresAtUtc}`|
|**ResetApprove**|`POST /api/reset/approve`|Verify token, set `Approved`, write audit|
|**ResetComplete**|`POST /api/reset/complete`|Mock-complete reset, set `Completed`, write audit|
|**ResetStatus**|`GET /api/reset/{id}/status`|Poll status|
|**UsersGet**|`GET /api/users/{email}`|Fetch basic user profile from `Users`|

### Request/Response Schemas

- **POST /api/reset/request**
    
    - Body: `{"userEmail":"john.smith@company.com"}`
        
    - Headers (optional): `Idempotency-Key: <guid-like>`
        
    - Response `201`: `{"id":"<guid>","status":"PendingApproval","expiresAtUtc":"<UTC>"}`
        
- **POST /api/reset/approve**
    
    - Body: `{"id":"<guid>","token":"<raw token>"}`  
        (Raw token is only logged in **Development** for MVP testing.)
        
    - Response `200`: `{"id":"<guid>","status":"Approved"}`
        
- **POST /api/reset/complete**
    
    - Body: `{"id":"<guid>"}`
        
    - Response `200`: `{"id":"<guid>","status":"Completed"}`
        
- **GET /api/reset/{id}/status`**
    
    - Response `200`:
        
        ```json
        {
          "id":"<guid>",
          "status":"PendingApproval|Approved|Completed|Rejected|Expired",
          "requestedAtUtc":"<UTC>",
          "expiresAtUtc":"<UTC>"
        }
        ```
        
- **GET /api/users/{email}**
    
    - Response `200`:
        
        ```json
        {
          "email":"john.smith@company.com",
          "firstName":"John",
          "lastName":"Smith",
          "supervisorEmail":"jane.doe@company.com",
          "department":"Engineering"
        }
        ```
        

---

# 5) Data Models (Essential Fields)

Use **Newtonsoft.Json** for Cosmos’ `id`:

## `Models/User.cs`

- `id` (lowercase) — **Newtonsoft `[JsonProperty("id")]`**
    
- `Email` (PK)
    
- `SupervisorEmail`
    
- `Department` (optional)
    
- `FirstName` (optional)
    
- `LastName` (optional)
    

## `Models/PasswordResetRequest.cs`

- `id` (GUID string) — **Newtonsoft `[JsonProperty("id")]`**
    
- `UserEmail` (PK)
    
- `RequestedBy`
    
- `RequestedAtUtc`
    
- `Status` (enum: `PendingApproval|Approved|Completed|Rejected|Expired`)
    
- `Token` → **store as `TokenHash`** (PBKDF2 format: `PBKDF2:<iterations>:<saltB64>:<hashB64>`)
    
- `TokenExpiresAtUtc`
    
- `Approval`:
    
    - `SupervisorEmail`
        
    - `ApprovedAtUtc` (nullable)
        
    - `ApproverIp` (nullable)
        
- `Audit` (list of `{ts, who, what}`)
    
- `IdempotencyKey` (optional)
    
- `ttl` (optional; if you enable container TTL later)
    

---

# 6) Core Services / DI

**Packages**

- `Microsoft.Azure.Cosmos` (v3)
    
- `Newtonsoft.Json`
    
- (optional) `Microsoft.ApplicationInsights.WorkerService`
    

**DI in `Program.cs`**

```csharp
builder.Services.AddApplicationInsightsTelemetryWorkerService();

builder.Services.AddSingleton<ICosmosFactory, CosmosFactory>();  // exposes typed Containers
builder.Services.AddSingleton<IUsersStore, UsersStore>();        // read by Email (PK)
builder.Services.AddSingleton<IResetsStore, ResetsStore>();      // create/replace + cross-partition get
builder.Services.AddSingleton<ITokenHasher, Pbkdf2TokenHasher>(); // PBKDF2 hash + verify

builder.Services.AddFunctionsWorkerDefaults();
```

**Cosmos access**

- `CosmosFactory` creates `CosmosClient` (ConnectionMode.Gateway) and surfaces:
    
    - `Users` container
        
    - `Resets` container
        
- `UsersStore`
    
    - `GetByEmailAsync(email)` → `ReadItemAsync<User>(id: email, PK: email)`
        
- `ResetsStore`
    
    - `CreateAsync(PasswordResetRequest)`
        
    - `ReplaceAsync(PasswordResetRequest)`
        
    - `GetByIdAsync(id, userEmail)` → point read (id + PK)
        
    - `GetByIdAsync(id)` → cross-partition query: `SELECT * FROM c WHERE c.id=@id`
        

**Security**

- Tokens are **random 32 bytes** (base64-url) → **hashed** with PBKDF2 (SHA256, 100k iter).
    
- **Never** store raw tokens. For MVP testing in **Development**, raw token is logged as a **Warning** to App Insights to let you call `/approve`.
    

---

# 7) Deployment

## Zip-deploy (reliable; avoids VS Code tenant issues)

```powershell
dotnet publish -c Release -o ./publish
Compress-Archive -Path publish\* -DestinationPath site.zip -Force
az functionapp deployment source config-zip -g rg-voice-reset-sea-dev -n fa-voice-reset-sea-dev --src site.zip
```

## Function keys (per function)

```powershell
az functionapp function keys list -g rg-voice-reset-sea-dev -n fa-voice-reset-sea-dev --function-name <FunctionName> --query default -o tsv
```

Use `?code=<key>` in calls.

---

# 8) Validation & Ops (no KQL required)

## Availability

```powershell
Invoke-WebRequest "https://fa-voice-reset-sea-dev.azurewebsites.net/api/healthz" | Select-Object StatusCode,Content
```

## CORS headers (PowerShell)

```powershell
$h=@{"Origin"="http://localhost:5173"}
$r=Invoke-WebRequest "https://fa-voice-reset-sea-dev.azurewebsites.net/api/healthz" -Headers $h
$r.StatusCode; $r.Headers["Access-Control-Allow-Origin"]
```

## App Insights (GUI only)

- **Live Metrics** → see real-time requests while you hit endpoints.
    
- **Search** → filter by _Requests_ and _Traces_.
    
    - Expect traces like:
        
        - `reset_request_created {Email} {RequestId} {Expires}`
            
        - `MVP ONLY (Dev): raw_token for {RequestId} = {Token}`
            
        - `reset_request_approved …`
            
        - `reset_request_completed …`
            

---

# 9) Test Script (end-to-end, PowerShell)

```powershell
$RG="rg-voice-reset-sea-dev"; $APP="fa-voice-reset-sea-dev"
$HOST = az functionapp show -g $RG -n $APP --query defaultHostName -o tsv

# 1) Create
$KEY_REQ = az functionapp function keys list -g $RG -n $APP --function-name ResetRequest --query default -o tsv
$BODY = @{ userEmail = "john.smith@company.com" } | ConvertTo-Json
$r = Invoke-RestMethod -Method Post -Uri "https://$HOST/api/reset/request?code=$KEY_REQ" -Body $BODY -ContentType "application/json"
$id = $r.id; $r

# 2) Get raw token from App Insights → Search (only in Development), then paste here:
$token = "<PASTE_RAW_TOKEN_FROM_LOG>"

# 3) Approve
$KEY_APP = az functionapp function keys list -g $RG -n $APP --function-name ResetApprove --query default -o tsv
$approveBody = @{ id = $id; token = $token } | ConvertTo-Json
$a = Invoke-RestMethod -Method Post -Uri "https://$HOST/api/reset/approve?code=$KEY_APP" -Body $approveBody -ContentType "application/json"
$a

# 4) Complete
$KEY_CMP = az functionapp function keys list -g $RG -n $APP --function-name ResetComplete --query default -o tsv
$cBody = @{ id = $id } | ConvertTo-Json
$c = Invoke-RestMethod -Method Post -Uri "https://$HOST/api/reset/complete?code=$KEY_CMP" -Body $cBody -ContentType "application/json"
$c

# 5) Status
$KEY_STS = az functionapp function keys list -g $RG -n $APP --function-name ResetStatus --query default -o tsv
$s = Invoke-RestMethod -Method Get -Uri "https://$HOST/api/reset/$id/status?code=$KEY_STS"
$s

# 6) Users
$KEY_USR = az functionapp function keys list -g $RG -n $APP --function-name UsersGet --query default -o tsv
$email="john.smith@company.com"
$u = Invoke-RestMethod -Method Get -Uri "https://$HOST/api/users/$email?code=$KEY_USR"
$u
```

---

# 10) Known Gotchas (and fixes)

- **400 “missing id” on CreateItemAsync**  
    Cause: Cosmos SDK (v3) uses **Newtonsoft.Json**; `[JsonPropertyName("id")]` (System.Text.Json) is ignored.  
    **Fix**: add `[Newtonsoft.Json.JsonProperty("id")]` on your `Id` properties.
    
- **Local run error: AzureWebJobsStorage not set**  
    **Fix A**: use real storage connection string in `local.settings.json`.  
    **Fix B**: run **Azurite** and set `UseDevelopmentStorage=true`.
    
- **VS Code Azure extension auth “no claims”**  
    **Fix**: Sign out/in, select correct tenant/subscription. If tenant blocks it, **zip-deploy** with CLI.
    
- **401 from functions**  
    You forgot `?code=<function-key>` or left `AuthorizationLevel.Function` on local. Use keys or flip to `Anonymous` for local only.
    

---

# 11) File/Folder Layout (essentials)

```
Functions/
  Healthz.cs
  ResetRequest.cs
  ResetApprove.cs
  ResetComplete.cs
  ResetStatus.cs
  UsersGet.cs

Models/
  User.cs
  PasswordResetRequest.cs  (includes enums + nested types)

Data/
  ICosmosFactory.cs
  CosmosFactory.cs
  IUsersStore.cs
  UsersStore.cs
  IResetsStore.cs
  ResetsStore.cs

Security/
  ITokenHasher.cs
  Pbkdf2TokenHasher.cs

Program.cs
local.settings.json           (local only, not committed)
```

---

# 12) What’s Next (post-MVP shortlist)

- **Auth**: swap Function keys for Easy Auth / Entra / API key header with HMAC.
    
- **Email**: wire **ACS Email** or **SendGrid** for supervisor token delivery (remove dev token logging).
    
- **TTL**: enable TTL on `PasswordResetRequests1` to auto-expire stale docs.
    
- **OpenAPI**: add swagger doc + UI.
    
- **CI/CD**: GitHub Actions with `azure/functions-action` and slot-based deploy.
    

---

This is the full, self-contained blueprint. If you want, I can turn it into a README.md you can drop into the repo, or generate a one-shot **bootstrap script** that provisions all Azure resources + CORS + settings in one go.
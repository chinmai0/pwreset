# Password Reset System - Two-Step Flow

A secure Azure Functions-based password reset system with ServiceNow integration and two-step approval flow.

## 🎯 Quick Start

### Prerequisites
- .NET 8 SDK
- Azure Functions Core Tools v4
- Azure Cosmos DB account
- ServiceNow instance (optional for testing)

### Setup

1. **Configure Settings**
   
   Update `local.settings.json` with your values:
   ```json
   {
     "Values": {
       "COSMOS_CONNECTION_STRING": "your_cosmos_connection_string",
       "COSMOS_DB": "PasswordResetDB",
       "COSMOS_USERS_CONTAINER": "Users",
       "COSMOS_RESETS_PENDING_CONTAINER": "PendingRequests",
       "COSMOS_RESETS_CONTAINER": "PasswordResetRequests1",
       "TOKEN_TTL_MINUTES": "30",
       "PASSWORD_TTL_MINUTES": "10",
       "PASSWORD_ENCRYPTION_KEY": "your_base64_encryption_key",
       "BYPASS_SUPERVISOR_APPROVAL": "true",
       "AZURE_FUNCTIONS_ENVIRONMENT": "Development",
       "SERVICENOW_BASE_URL": "https://your_instance.service-now.com/",
       "SERVICENOW_USERNAME": "your_username",
       "SERVICENOW_PASSWORD": "your_password",
       "SERVICENOW_TABLE": "u_tt_pwd_rst_req"
     }
   }
   ```

2. **Start the Function App**
   ```powershell
   func start
   ```

3. **Run Tests**
   ```powershell
   # Ensure test user exists in Cosmos DB Users container first
   .\test-flow3.ps1
   ```

## 📋 Two-Step Flow

### With Bypass Enabled (`BYPASS_SUPERVISOR_APPROVAL=true`)

1. **First Request** - User initiates reset
   - `POST /api/reset/request` with `{ "userEmail": "user@example.com" }`
   - Creates request with status `PendingApproval`
   - Sends ServiceNow ticket to supervisor

2. **Second Request** - User requests password link
   - `POST /api/reset/request` with same email
   - In development, use the dev bypass button (calls `POST /api/dev/approve`) to approve pending requests
   - After approval, generates password and creates retrieval link (10 min TTL)
   - Updates ServiceNow ticket with password link

3. **Retrieve Password** - User gets password
   - `GET /api/reset/{id}/password`
   - Returns plaintext password (one-time use only)

### Without Bypass (Production Flow)

1. **First Request** - User initiates reset
2. **Supervisor Approves** - Via ServiceNow callback
   - ServiceNow calls `POST /api/servicenow/approval`
3. **Second Request** - User requests password link
4. **Retrieve Password** - User gets password

## 🔐 Security Features

- **AES-256-GCM Encryption** - Passwords encrypted at rest
- **One-Time Retrieval** - Password can only be viewed once
- **Short TTL** - Password link expires in 10 minutes (configurable)
- **Audit Trail** - All actions logged with timestamps and IPs
- **No Plaintext Storage** - ServiceNow never sees the actual password
- **PBKDF2 Token Hashing** - Approval tokens securely hashed

## 📂 Project Structure

```
pwreset0/
├── Functions/              # Azure Functions endpoints
│   ├── ResetRequest.cs            # POST /api/reset/request
│   ├── ResetPasswordRetrieve.cs   # GET /api/reset/{id}/password
│   ├── ResetStatus.cs             # GET /api/reset/{id}/status
│   ├── ServiceNowApprovalCallback.cs  # POST /api/servicenow/approval
│   └── UsersGet.cs                # GET /api/users/{email}
├── Data/                   # Cosmos DB data access
│   ├── CosmosFactory.cs
│   ├── UsersStore.cs
│   └── ResetsStore.cs
├── Models/                 # Data models
│   ├── User.cs
│   └── PasswordResetRequest.cs
├── Security/               # Encryption & hashing
│   ├── AesPasswordEncryptor.cs
│   ├── SecurePasswordGenerator.cs
│   └── Pbkdf2TokenHasher.cs
├── Notifications/          # ServiceNow integration
│   └── ServiceNowApprovalNotifier.cs
├── test-flow3.ps1          # Test script
└── delete-reset-request.ps1  # Helper script
```

## 📚 Documentation

- **[TWO_STEP_FLOW_GUIDE.md](TWO_STEP_FLOW_GUIDE.md)** - Detailed flow documentation
- **[FIXES_AND_TESTING.md](FIXES_AND_TESTING.md)** - Recent fixes and testing instructions
- **[SERVICENOW_SETUP_GUIDE.md](SERVICENOW_SETUP_GUIDE.md)** - ServiceNow configuration guide
- **[SERVICENOW_INTEGRATION.md](SERVICENOW_INTEGRATION.md)** - Integration implementation details
- **[pwreset-spec.md](pwreset-spec.md)** - Complete project specification

## 🧪 Testing

### Clean Test Environment

If you encounter 409 Conflict errors:

1. Delete existing reset request from Cosmos DB:
   - Azure Portal → Cosmos DB → Data Explorer
   - Navigate to PasswordResetRequests1 container
   - Delete document for your test user

2. Or run:
   ```powershell
   .\delete-reset-request.ps1
   ```

### Run Full Flow Test

```powershell
.\test-flow3.ps1
```

Expected output:
- ✅ First request returns `PendingApproval`
- ✅ Second request returns `Approved` with password link
- ✅ Password retrieval succeeds
- ✅ Second retrieval attempt fails (410 Gone)

## 🔧 Configuration Reference

| Setting | Required | Description |
|---------|----------|-------------|
| `BYPASS_SUPERVISOR_APPROVAL` | No | `true` = enable dev bypass endpoint/button in Development; no auto-approve; `false` = require ServiceNow approval (default) |
| `PASSWORD_TTL_MINUTES` | No | Password retrieval link expiry (default: 10) |
| `TOKEN_TTL_MINUTES` | No | Approval token expiry (default: 30) |
| `PASSWORD_ENCRYPTION_KEY` | Yes | Base64-encoded 32-byte AES key |
| `AZURE_FUNCTIONS_ENVIRONMENT` | No | Set to `Development` to enable dev logging |

## 🚨 Troubleshooting

### 500 Internal Server Error
- Check that `PASSWORD_ENCRYPTION_KEY` is set and valid (32-byte Base64)
- Verify Cosmos DB connection string is correct

### 409 Conflict
- Delete existing reset request from Cosmos DB
- Or change test user email to a fresh user

### ServiceNow Errors
- Non-blocking - flow continues even if ServiceNow fails
- Check `SERVICENOW_*` settings in configuration
- Verify ServiceNow credentials and table exists

### Password Link Not Logged
- Ensure `AZURE_FUNCTIONS_ENVIRONMENT=Development`
- Check logs after second request (post-approval)

## 📝 License

Part of the VoiceReset password reset system.


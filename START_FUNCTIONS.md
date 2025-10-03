# How to Start and Test the Azure Functions App

## ✅ Starting the Function App

### Option 1: Start from Build Output Directory (Recommended)
```powershell
cd bin\Debug\net8.0
func start --port 7071
```

### Option 2: Use Visual Studio Code
1. Press `F5` or go to **Run → Start Debugging**
2. The function will start automatically on port 7117

### Option 3: Use the Launch Settings Port
```powershell
func start --port 7117
```

---

## 📍 Current Configuration

- **Local URL**: `http://localhost:7071/api/`
- **Configured Port** (from launchSettings.json): `7117`
- **Default func port**: `7071`

---

## 🧪 Testing the ResetRequest Endpoint

### Test with PowerShell

```powershell
# Test Request
$body = @{ userEmail = 'john.smith@company.com' } | ConvertTo-Json
Invoke-RestMethod -Method Post `
  -Uri 'http://localhost:7071/api/reset/request' `
  -Body $body `
  -ContentType 'application/json'
```

### Expected Response
```json
{
  "id": "c387ca9a-6b05-4247-9ab9-5bdb019077e0",
  "status": "PendingApproval",
  "expiresAtUtc": "2025-10-03T10:26:53.945Z",
  "rawToken": "AbCd1234..." // Only in Development mode
}
```

---

## 🔍 Verifying ServiceNow Integration

After sending a request, check:

1. **Console Logs** - Look for:
   ```
   ServiceNow incident created for {RequestId}
   ```

2. **ServiceNow Table** - Navigate to:
   - URL: https://dev224065.service-now.com/
   - Table: `u_tt_pwd_rst_req`
   - Verify new record exists with:
     - Status: "Pending"
     - User mail: john.smith@company.com
     - Token in notes field

3. **Cosmos DB** - Check `PasswordResetRequests` container for the new document

---

## 📋 Available Endpoints

| Endpoint | Method | URL | Auth |
|----------|--------|-----|------|
| **Reset Request** | POST | `/api/reset/request` | Anonymous |
| **Reset Approve** | POST | `/api/reset/approve` | Anonymous |
| **Reset Complete** | POST | `/api/reset/complete` | Function |
| **Reset Status** | GET | `/api/reset/{id}/status` | Function |
| **Users Get** | GET | `/api/users/{email}` | Function |

---

## 🛠️ Troubleshooting

### Issue: Port already in use

```powershell
# Find process using port 7071
netstat -ano | Select-String "7071"

# Kill the process (replace XXXXX with PID)
Stop-Process -Id XXXXX -Force
```

### Issue: Functions not loading

1. **Rebuild the project**:
   ```powershell
   dotnet clean
   dotnet build
   ```

2. **Check functions.metadata**:
   ```powershell
   Get-Content bin\Debug\net8.0\functions.metadata
   ```

3. **Start from build directory**:
   ```powershell
   cd bin\Debug\net8.0
   func start
   ```

### Issue: 404 Not Found

- Make sure you're using the correct URL: `http://localhost:7071/api/reset/request`
- NOT: `http://localhost:7071/reset/request` (missing `/api/`)
- Wait 15-20 seconds after starting for all functions to load

### Issue: ServiceNow not receiving records

1. **Check local.settings.json**:
   ```json
   {
     "SERVICENOW_BASE_URL": "https://dev224065.service-now.com/",
     "SERVICENOW_USERNAME": "admin",
     "SERVICENOW_PASSWORD": "MS7=p9h/smRN",
     "SERVICENOW_TABLE": "u_tt_pwd_rst_req"
   }
   ```

2. **Check console logs** for errors:
   - `servicenow_notify_failed`
   - `ServiceNow notification timed out`

3. **Verify ServiceNow credentials**:
   ```powershell
   # Test ServiceNow API access
   $cred = "admin:MS7=p9h/smRN"
   $bytes = [System.Text.Encoding]::UTF8.GetBytes($cred)
   $base64 = [System.Convert]::ToBase64String($bytes)
   
   Invoke-RestMethod -Method Get `
     -Uri 'https://dev224065.service-now.com/api/now/table/u_tt_pwd_rst_req?sysparm_limit=1' `
     -Headers @{ Authorization = "Basic $base64" }
   ```

---

## ⚡ Quick Start Script

Save this as `start-and-test.ps1`:

```powershell
# Kill any existing func process
Get-Process -Name "func" -ErrorAction SilentlyContinue | Stop-Process -Force

# Navigate to build output
cd bin\Debug\net8.0

# Start function app in background
Start-Process powershell -ArgumentList "-NoExit", "-Command", "func start --port 7071" -WindowStyle Normal

# Wait for startup
Write-Host "Waiting for function app to start..."
Start-Sleep -Seconds 20

# Go back to project root
cd ../../..

# Test the endpoint
$body = @{ userEmail = 'john.smith@company.com' } | ConvertTo-Json
Write-Host "`nTesting /api/reset/request endpoint...`n"

try {
    $response = Invoke-RestMethod -Method Post `
        -Uri 'http://localhost:7071/api/reset/request' `
        -Body $body `
        -ContentType 'application/json'
    
    Write-Host "✅ Success!" -ForegroundColor Green
    Write-Host "Request ID: $($response.id)"
    Write-Host "Status: $($response.status)"
    Write-Host "Expires: $($response.expiresAtUtc)"
    
    if ($response.rawToken) {
        Write-Host "`n⚠️  Dev Token (for testing): $($response.rawToken)" -ForegroundColor Yellow
    }
}
catch {
    Write-Host "❌ Error: $_" -ForegroundColor Red
}
```

Run it with:
```powershell
.\start-and-test.ps1
```

---

## 📚 Additional Resources

- **Full Integration Guide**: `SERVICENOW_INTEGRATION.md`
- **Payload Reference**: `Notifications/SERVICENOW_PAYLOAD.json`
- **API Documentation**: `Notifications/README.md`
- **Project Spec**: `pwreset-spec.md`

---

**Status**: ✅ Function app running on `http://localhost:7071`
**ServiceNow**: ✅ Configured with table `u_tt_pwd_rst_req`


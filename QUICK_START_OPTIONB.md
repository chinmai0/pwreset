# Quick Start Guide - Option B Password Delivery

## 🚀 Get Started in 5 Minutes

### Step 1: Generate Encryption Key

Run this in PowerShell:

```powershell
$bytes = 1..32 | ForEach-Object { Get-Random -Minimum 0 -Maximum 256 }
$key = [Convert]::ToBase64String($bytes)
Write-Host "`nYour encryption key (add to local.settings.json):`n"
Write-Host "PASSWORD_ENCRYPTION_KEY=$key" -ForegroundColor Green
```

### Step 2: Update local.settings.json

Add these settings to your `local.settings.json`:

```json
{
  "Values": {
    "PASSWORD_ENCRYPTION_KEY": "YOUR_KEY_FROM_STEP_1",
    "PASSWORD_TTL_MINUTES": "10",
    "FUNCTION_APP_BASE_URL": "http://localhost:7071",
    "AUTO_APPROVE_ON_SERVICENOW": "true"
  }
}
```

### Step 3: Build & Start

```powershell
dotnet build
cd bin\Debug\net8.0
func start --port 7071
```

### Step 4: Test the Flow

```powershell
# 1. Create reset request
$body = @{ userEmail = 'john.smith@company.com' } | ConvertTo-Json
$r = Invoke-RestMethod -Method Post `
  -Uri 'http://localhost:7071/api/reset/request' `
  -Body $body `
  -ContentType 'application/json'

Write-Host "`nRequest ID: $($r.id)"
Write-Host "Status: $($r.status)"

# 2. Retrieve password (one-time use)
$pwd = Invoke-RestMethod -Method Get `
  -Uri "http://localhost:7071/api/reset/$($r.id)/password"

Write-Host "`nGenerated Password: $($pwd.password)" -ForegroundColor Cyan

# 3. Try again - should fail
try {
    Invoke-RestMethod -Method Get `
      -Uri "http://localhost:7071/api/reset/$($r.id)/password"
} catch {
    Write-Host "`n✅ Expected: Password already retrieved" -ForegroundColor Green
}
```

---

## 📋 What to Expect

### Console Output

```
ServiceNow incident created successfully for {RequestId}
reset_request_auto_approved {Email} {RequestId} via ServiceNow ticket creation
password_retrieved {RequestId} {ClientIp}
password_already_retrieved {RequestId} {PreviousRetrievalTime}
```

### ServiceNow Ticket

The ticket will contain:
```
Password reset request.

Approval Token: AbCd1234...

Password Retrieval Link (one-time use, expires in 10 minutes):
http://localhost:7071/api/reset/abc-123/password
```

---

## ✅ Success Indicators

- [x] Request returns status "Approved"
- [x] ServiceNow ticket created with retrieval link
- [x] First password retrieval succeeds (200 OK)
- [x] Second retrieval fails (410 Gone)
- [x] Password is strong (16 chars, mixed case, digits, special)
- [x] Cosmos DB shows `PasswordRetrievedAtUtc` timestamp

---

## 🛠️ Troubleshooting

### Error: "PASSWORD_ENCRYPTION_KEY is required"

Add the encryption key from Step 1 to `local.settings.json`.

### Error: "Failed to decrypt password"

The encryption key may have changed. Generate a new key and restart.

### Password retrieval returns 404

The request ID may be incorrect. Check the response from Step 4.1.

---

## 🚢 Deploy to Azure

```powershell
# 1. Generate encryption key (save this securely!)
$bytes = 1..32 | ForEach-Object { Get-Random -Minimum 0 -Maximum 256 }
$key = [Convert]::ToBase64String($bytes)

# 2. Set Azure configuration
az functionapp config appsettings set `
  -g rg-voice-reset-sea-dev `
  -n fa-voice-reset-sea-dev `
  --settings `
    PASSWORD_ENCRYPTION_KEY="$key" `
    PASSWORD_TTL_MINUTES=10 `
    FUNCTION_APP_BASE_URL="https://fa-voice-reset-sea-dev.azurewebsites.net" `
    AUTO_APPROVE_ON_SERVICENOW=true

# 3. Build and deploy
dotnet publish -c Release -o ./publish
Compress-Archive -Path publish\* -DestinationPath site.zip -Force
az functionapp deployment source config-zip `
  -g rg-voice-reset-sea-dev `
  -n fa-voice-reset-sea-dev `
  --src site.zip
```

---

## 📚 Next Steps

- Read `PASSWORD_DELIVERY_OPTIONB.md` for full documentation
- Set up Application Insights alerts for retrieval failures
- Configure ServiceNow email templates
- Test key rotation procedure

**Ready to go!** 🎉


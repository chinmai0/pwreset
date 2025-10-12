# --- Configuration ---
$userEmail = 'john.smith@company.com' # Use an email that exists in your Cosmos DB Users container
$baseUrl = 'http://localhost:7071/api' # Your local function app URL

# --- Test Flow ---

Write-Host "--- Starting Two-Step Flow Test (Bypass Enabled) ---`n"
Write-Host "NOTE: If you get a 409 Conflict, delete any existing reset requests for this user in Cosmos DB.`n"

# 1. First Request: Initiate Password Reset
# This should create a pending request in Cosmos DB and would normally send a ServiceNow ticket.
Write-Host "1. Making first request to /api/reset/request..."
$body1 = @{ userEmail = $userEmail } | ConvertTo-Json
try {
    $r1 = Invoke-RestMethod -Method Post `
      -Uri "$baseUrl/reset/request" `
      -Body $body1 `
      -ContentType 'application/json' -ErrorAction Stop
    
    Write-Host "   First Request Response Status: $($r1.status)"
    Write-Host "   Request ID: $($r1.id)`n"
    if ($r1.status -ne 'PendingApproval') {
        Write-Warning "Expected status 'PendingApproval' but got '$($r1.status)'. Check logs."
    }
} catch {
    Write-Host "   Error on first request: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host "   If 409 Conflict, delete existing reset request for $userEmail from Cosmos DB`n" -ForegroundColor Yellow
    exit
}

# 2. Dev Bypass Approval (Development only):
# If BYPASS_SUPERVISOR_APPROVAL=true and running in Development, approve via dev endpoint
Write-Host "2. Calling /api/dev/approve to approve pending request (dev only)..."
$devApproveBody = @{ requestId = $r1.id; userEmail = $userEmail } | ConvertTo-Json
try {
    $dev = Invoke-RestMethod -Method Post `
      -Uri "$baseUrl/dev/approve" `
      -Body $devApproveBody `
      -ContentType 'application/json' -ErrorAction Stop
    Write-Host "   Dev Bypass Response: $($dev.status)`n"
} catch {
    Write-Host "   Dev bypass not available or failed (this is expected in prod). $_" -ForegroundColor Yellow
}

# 3. Second Request: Request Password Link (after approval)
Write-Host "3. Making second request to /api/reset/request (after approval)..."
$body2 = @{ userEmail = $userEmail } | ConvertTo-Json
try {
    $r2 = Invoke-RestMethod -Method Post `
      -Uri "$baseUrl/reset/request" `
      -Body $body2 `
      -ContentType 'application/json' -ErrorAction Stop
    
    Write-Host "   Second Request Response Status: $($r2.status)"
    Write-Host "   Password link expires: $($r2.passwordRetrievalExpiresAtUtc)`n"

    if ($r2.status -eq 'Approved') {
        Write-Host "✅ Request successfully auto-approved and password link issued (Bypass Enabled).`n"
        $requestId = $r2.id
    } else {
        Write-Error "Second request failed to auto-approve. Status: $($r2.status)"
        exit
    }
} catch {
    Write-Host "   Error on second request: $($_.Exception.Message)" -ForegroundColor Red
    exit
}

# 3. Retrieve Password:
# This should return the plaintext password.
Write-Host "4. Retrieving password from /api/reset/$requestId/password..."
$pwd = Invoke-RestMethod -Method Get `
  -Uri "$baseUrl/reset/$requestId/password"

Write-Host "   Generated Password: $($pwd.password)`n"
if ($null -eq $pwd.password) {
    Write-Warning "Password retrieval failed or returned empty. Check logs."
}

# 4. Attempt to retrieve password again (should fail as it's one-time use)
Write-Host "5. Attempting to retrieve password again (should fail)..."
try {
    Invoke-RestMethod -Method Get `
      -Uri "$baseUrl/reset/$requestId/password" -ErrorAction Stop
} catch {
    Write-Host "   Expected error: $($_.Exception.Message)"
    if ($_.Exception.Message -like "*Password has already been retrieved*") {
        Write-Host "✅ Correctly failed: Password has already been retrieved.`n"
    } else {
        Write-Warning "Unexpected error on second password retrieval attempt."
    }
}

Write-Host "--- Test Complete ---"
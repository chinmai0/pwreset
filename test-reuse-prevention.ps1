# --- Test for Security Issue: Prevent Reuse of Completed Reset Requests ---
# This test verifies that after a user retrieves their password, they cannot
# bypass approval by requesting again with the same completed request.

# --- Configuration ---
$userEmail = 'john.smith@company.com' # Use an email that exists in your Cosmos DB Users container
$baseUrl = 'http://localhost:7071/api' # Your local function app URL

Write-Host "=== Testing Security Fix: Prevent Completed Request Reuse ===" -ForegroundColor Cyan
Write-Host ""
Write-Host "Scenario:" -ForegroundColor Yellow
Write-Host "  1. User requests reset" -ForegroundColor Yellow
Write-Host "  2. Supervisor approves (or dev bypass approves)" -ForegroundColor Yellow
Write-Host "  3. User successfully retrieves password" -ForegroundColor Yellow
Write-Host "  4. User requests reset AGAIN" -ForegroundColor Yellow
Write-Host "  5. Should FAIL - require new approval cycle`n" -ForegroundColor Yellow

# Step 1: First request (initiates reset)
Write-Host "Step 1: Making first request (initiates reset)..." -ForegroundColor Green
$body1 = @{ userEmail = $userEmail } | ConvertTo-Json
try {
    $r1 = Invoke-RestMethod -Method Post `
      -Uri "$baseUrl/reset/request" `
      -Body $body1 `
      -ContentType 'application/json' -ErrorAction Stop
    
    Write-Host "  ✅ Request created: ID=$($r1.id), Status=$($r1.status)" -ForegroundColor White
    $requestId = $r1.id
} catch {
    Write-Host "  ❌ Error: $($_.Exception.Message)" -ForegroundColor Red
    if ($_ -like "*409*" -or $_ -like "*Conflict*") {
        Write-Host "  NOTE: You may have an existing request. Delete it from Cosmos DB or wait for it to expire." -ForegroundColor Yellow
    }
    exit 1
}

# Step 2: Approve (dev bypass) then request password link
Write-Host "`nStep 2: Approving via dev bypass (if available), then issuing password link..." -ForegroundColor Green
$devBody = @{ requestId = $requestId; userEmail = $userEmail } | ConvertTo-Json
try {
    Invoke-RestMethod -Method Post `
      -Uri "$baseUrl/dev/approve" `
      -Body $devBody `
      -ContentType 'application/json' -ErrorAction Stop | Out-Null
} catch {
    Write-Host "  (Dev bypass not available or failed; ensure you are in Development and bypass enabled)" -ForegroundColor Yellow
}

$body2 = @{ userEmail = $userEmail } | ConvertTo-Json
try {
    $r2 = Invoke-RestMethod -Method Post `
      -Uri "$baseUrl/reset/request" `
      -Body $body2 `
      -ContentType 'application/json' -ErrorAction Stop
    
    Write-Host "  ✅ Request approved: Status=$($r2.status)" -ForegroundColor White
    Write-Host "  Password link expires at: $($r2.passwordRetrievalExpiresAtUtc)" -ForegroundColor White
    $requestId = $r2.id
} catch {
    Write-Host "  ❌ Error: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

# Step 3: Retrieve password
Write-Host "`nStep 3: Retrieving password..." -ForegroundColor Green
try {
    $pwd = Invoke-RestMethod -Method Get `
      -Uri "$baseUrl/reset/$requestId/password" -ErrorAction Stop
    
    Write-Host "  ✅ Password retrieved: $($pwd.password)" -ForegroundColor White
    Write-Host "  Request should now be marked as 'Completed'" -ForegroundColor White
} catch {
    Write-Host "  ❌ Error: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

# Step 4: Check request status (should be Completed)
Write-Host "`nStep 4: Checking request status..." -ForegroundColor Green
try {
    $status = Invoke-RestMethod -Method Get `
      -Uri "$baseUrl/reset/$requestId/status" -ErrorAction Stop
    
    Write-Host "  Status: $($status.status)" -ForegroundColor White
    if ($status.status -eq 'Completed') {
        Write-Host "  ✅ Request correctly marked as Completed" -ForegroundColor Green
    } else {
        Write-Host "  ⚠️  Warning: Expected 'Completed', got '$($status.status)'" -ForegroundColor Yellow
    }
} catch {
    Write-Host "  ❌ Error: $($_.Exception.Message)" -ForegroundColor Red
}

# Step 5: CRITICAL TEST - Try to request again (should be REJECTED)
Write-Host "`nStep 5: CRITICAL TEST - Attempting to request reset again..." -ForegroundColor Green
Write-Host "  This should FAIL with 409 Conflict (Completed request cannot be reused)" -ForegroundColor Cyan
$body3 = @{ userEmail = $userEmail } | ConvertTo-Json
try {
    $r3 = Invoke-RestMethod -Method Post `
      -Uri "$baseUrl/reset/request" `
      -Body $body3 `
      -ContentType 'application/json' -ErrorAction Stop
    
    # If we get here, the security fix FAILED
    Write-Host "  ❌❌❌ SECURITY ISSUE: Request succeeded when it should have failed!" -ForegroundColor Red
    Write-Host "  This is the vulnerability - user can bypass approval!" -ForegroundColor Red
    Write-Host "  Response: $($r3 | ConvertTo-Json)" -ForegroundColor Red
    exit 1
} catch {
    # We WANT this to fail
    $errorMsg = $_.ErrorDetails.Message
    if ($errorMsg -like "*Completed*" -or $errorMsg -like "*expired*" -or $errorMsg -like "*rejected*") {
        Write-Host "  ✅✅✅ SECURITY FIX WORKING: Request correctly rejected!" -ForegroundColor Green
        Write-Host "  Error message: $errorMsg" -ForegroundColor White
    } elseif ($_ -like "*409*" -or $_ -like "*Conflict*") {
        Write-Host "  ✅ Request rejected with 409 Conflict (as expected)" -ForegroundColor Green
        Write-Host "  Error: $errorMsg" -ForegroundColor White
    } else {
        Write-Host "  ⚠️  Request failed, but with unexpected error:" -ForegroundColor Yellow
        Write-Host "  $errorMsg" -ForegroundColor White
    }
}

Write-Host "`n=== Test Complete ===" -ForegroundColor Cyan
Write-Host "If you saw '✅✅✅ SECURITY FIX WORKING', the vulnerability is fixed!" -ForegroundColor Green
Write-Host ""


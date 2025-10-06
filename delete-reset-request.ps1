# Script to delete existing password reset request from Cosmos DB
# This helps reset the test environment to a clean state

param(
    [Parameter(Mandatory=$false)]
    [string]$UserEmail = "john.smith@company.com"
)

Write-Host "This script will help you clean up existing reset requests for: $UserEmail`n" -ForegroundColor Cyan

Write-Host "To delete the existing reset request from Cosmos DB, follow these steps:" -ForegroundColor Yellow
Write-Host ""
Write-Host "1. Open Azure Portal: https://portal.azure.com" -ForegroundColor White
Write-Host "2. Navigate to your Cosmos DB account: passwordreset-cosmos" -ForegroundColor White
Write-Host "3. Go to Data Explorer" -ForegroundColor White
Write-Host "4. Expand: PasswordResetDB > PasswordResetRequests > Items" -ForegroundColor White
Write-Host "5. Find the document with userEmail = '$UserEmail'" -ForegroundColor White
Write-Host "6. Click on it and press Delete" -ForegroundColor White
Write-Host ""
Write-Host "Alternatively, you can use the Cosmos DB query:" -ForegroundColor Yellow
Write-Host "SELECT * FROM c WHERE c.userEmail = '$UserEmail'" -ForegroundColor Green
Write-Host ""
Write-Host "After deletion, run: .\test-flow3.ps1" -ForegroundColor Cyan


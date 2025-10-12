# Email Service Configuration Guide

## Overview

The application now sends password retrieval links **directly via email** to the user's secondary email address (not through ServiceNow). This document explains how to configure the email service.

## Three-Step Flow (Verified)

### ✅ Step 1: User Resets Password → ServiceNow Ticket Raised
- User submits password reset request
- System creates a ServiceNow ticket with status "Pending Approval"
- Supervisor receives notification via ServiceNow email with approval token
- **ServiceNow is used for approval workflow only**

### ✅ Step 2: Supervisor Approves OR Dev Bypass
- **Option A:** Supervisor approves via ServiceNow webhook callback
- **Option B:** Dev-only manual bypass via `/api/dev/approve` when `BYPASS_SUPERVISOR_APPROVAL=true`
- Request status changes to "Approved"

### ✅ Step 3: User Requests Again → Direct Email with Password Link
- User makes a second request to retrieve the password
- System generates temporary password and one-time retrieval link
- **System sends email DIRECTLY to user's secondary email (NOT via ServiceNow)**
- Email contains the password retrieval link that expires in 10 minutes

---

## Email Service Configuration

The application supports **two email providers**:

1. **Azure Communication Services Email** (Recommended for Azure deployments)
2. **SendGrid** (Alternative option)

Configure **one** of these services by setting the appropriate environment variables.

---

## Option 1: Azure Communication Services Email (Recommended)

### Prerequisites
1. Create an Azure Communication Services resource in Azure Portal
2. Add an Email Communication Service
3. Verify your domain or use the free Azure subdomain
4. Get your connection string and endpoint

### Configuration Variables

Add these to your `local.settings.json` (development) or Application Settings (production):

```json
{
  "Values": {
    "AZURE_COMMUNICATION_EMAIL_ENDPOINT": "https://your-resource.communication.azure.com",
    "AZURE_COMMUNICATION_EMAIL_API_KEY": "your-api-key-here",
    "AZURE_COMMUNICATION_EMAIL_FROM": "DoNotReply@your-verified-domain.com"
  }
}
```

### How to Get Values

1. **Endpoint**: In Azure Portal → Communication Services → Overview → Copy "Endpoint"
2. **API Key**: Communication Services → Keys → Copy "Primary key"
3. **From Address**: Email Communication Services → Provision → Use a verified sender address

### Azure Portal Setup

```bash
# Create Communication Service
az communication create \
  --name "pwreset-comm-service" \
  --location "global" \
  --resource-group "your-rg"

# Link Email Service
az communication email domain create \
  --domain-name "your-domain.com" \
  --resource-group "your-rg"
```

---

## Option 2: SendGrid

### Prerequisites
1. Create a SendGrid account (free tier available)
2. Verify your sender email address
3. Generate an API key

### Configuration Variables

Add these to your `local.settings.json` (development) or Application Settings (production):

```json
{
  "Values": {
    "SENDGRID_API_KEY": "SG.xxxxxxxxxxxxxxxxxxxxxxxxxx",
    "SENDGRID_FROM_EMAIL": "noreply@yourdomain.com"
  }
}
```

### How to Get Values

1. **API Key**: SendGrid Dashboard → Settings → API Keys → Create API Key
   - Give it "Mail Send" permissions
2. **From Email**: SendGrid Dashboard → Settings → Sender Authentication → Verify sender

---

## Development/Testing Mode

If **neither** email service is configured, the system will:
- Log the password retrieval link to the console/Application Insights
- Still continue the flow successfully
- This allows local testing without email setup

**Important:** In production, you MUST configure an email service!

---

## Verification

### Test the Email Flow

1. **Create a test user** with a secondary email:
   ```json
   {
     "email": "testuser@company.com",
     "supervisorEmail": "supervisor@company.com",
     "secondaryEmail": "testuser.personal@gmail.com"
   }
   ```

2. **Make first request** (creates ServiceNow ticket):
   ```bash
   POST /api/reset/request
   {
     "userEmail": "testuser@company.com"
   }
   ```

3. **Approve the request** (via webhook or bypass)

4. **Make second request** (triggers email):
   ```bash
   POST /api/reset/request
   {
     "userEmail": "testuser@company.com"
   }
   ```

5. **Check secondary email** for password retrieval link

### Logs to Monitor

- **Email sent successfully:**
  ```
  Password retrieval email sent to {secondaryEmail} for {requestId}
  ```

- **Email service not configured:**
  ```
  No email service configured. Set either Azure Communication Services or SendGrid config.
  ```

- **Email send failed:**
  ```
  Failed to send password retrieval email to {secondaryEmail} for {requestId}
  ```

---

## Email Template

The email sent to users includes:

- **Subject:** "Your Password Reset Link - Action Required"
- **Content:**
  - Approval confirmation message
  - One-time password retrieval link button
  - Expiration warning (10 minutes)
  - Security instructions
  - Plain-text fallback link

### Sample Email

```
Your password reset request for testuser@company.com has been approved by your supervisor.

Click the button below to retrieve your temporary password:

[Retrieve Password Button]

⚠️ IMPORTANT:
- This link expires in 10 minutes
- The link can only be used ONCE
- Do not share this link with anyone
- Change your password immediately after logging in
```

---

## Security Considerations

1. **No Passwords in Email:** The email contains only a link, never the actual password
2. **One-Time Use:** The retrieval link can only be used once
3. **Short Expiration:** Link expires in 10 minutes (configurable via `PASSWORD_TTL_MINUTES`)
4. **Secondary Email Only:** Link is sent to verified secondary email, not primary
5. **Audit Trail:** All email sends are logged with request ID

---

## Troubleshooting

### Email Not Received

1. **Check spam/junk folder**
2. **Verify secondary email is set** in user record
3. **Check Application Insights** for email send logs
4. **Verify email service config** is correct
5. **Test email provider** credentials separately

### Azure Communication Services Errors

- **403 Forbidden:** Check API key is correct and has permissions
- **400 Bad Request:** Verify sender email is verified in Azure
- **Timeout:** Check endpoint URL is correct

### SendGrid Errors

- **401 Unauthorized:** API key is invalid or expired
- **403 Forbidden:** Sender email not verified
- **Rate Limited:** Upgrade SendGrid plan or wait

---

## Configuration Variables Reference

| Variable | Required | Description | Example |
|----------|----------|-------------|---------|
| `AZURE_COMMUNICATION_EMAIL_ENDPOINT` | No* | Azure Communication Services endpoint | `https://mycomm.communication.azure.com` |
| `AZURE_COMMUNICATION_EMAIL_API_KEY` | No* | Azure Communication Services API key | `your-key-here` |
| `AZURE_COMMUNICATION_EMAIL_FROM` | No* | Verified sender email address | `noreply@verified-domain.com` |
| `SENDGRID_API_KEY` | No* | SendGrid API key | `SG.xxxxxxxxxxxx` |
| `SENDGRID_FROM_EMAIL` | No* | SendGrid verified sender email | `noreply@yourdomain.com` |
| `PASSWORD_TTL_MINUTES` | No | Password link expiration (default: 10) | `10` |

*At least one email service must be configured for production use.

---

## Next Steps

1. ✅ Configure email service (Azure or SendGrid)
2. ✅ Update `local.settings.json` or Azure App Settings
3. ✅ Test the complete flow end-to-end
4. ✅ Monitor Application Insights for email send logs
5. ✅ Update user records with secondary email addresses



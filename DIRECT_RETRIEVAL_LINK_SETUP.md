# Direct Password Retrieval Link Setup Guide

## Overview

This feature sends an email to the user with a direct link to retrieve their password after supervisor approval. The link bypasses the email input and status check steps, taking users directly to the password retrieval page.

## Architecture

```
ServiceNow/Logic App Approval Flow:
1. Supervisor approves in ServiceNow
2. Logic App receives approval callback
3. Logic App calls ServiceNowApprovalCallback function (marks request as approved)
4. Logic App calls SendApprovalNotification function (sends email with direct link)
5. User receives email with link: https://yourapp.com/retrieve/{requestId}
6. User clicks link → Frontend route /retrieve/:id → Fetches password directly
```

## Backend Components

### 1. SendApprovalNotification Function
**Location:** `Functions/SendApprovalNotification.cs`

**Purpose:** Sends an email with a direct retrieval link after approval

**Endpoint:** `POST /api/notifications/approval`

**Request Body (choose one):**
```json
{
  "ticketNumber": "47bb2d2583e072104613f496feaad369"
}
```
OR
```json
{
  "requestId": "974f4f01-a3d4-4632-99d5-1be78af9961b"
}
```

**Note:** Logic Apps typically use `ticketNumber` (ServiceNowTicketNumber). The function will look up the GUID and send the email with the GUID-based link.

**Response:**
```json
{
  "sent": true,
  "message": "Notification sent successfully"
}
```

**Authorization:** Function-level (`AuthorizationLevel.Function`)

### 2. Email Service
**Location:** `Notifications/AzureCommunicationEmailService.cs`

Already configured to send password retrieval emails with direct links.

### 3. Password Retrieval Function
**Location:** `Functions/ResetPasswordRetrieve.cs`

**Endpoint:** `GET /api/reset/{id}/password`

Returns the password (one-time use only).

## Frontend Components

### 1. Password Retrieve Component
**Location:** `frontend/src/app/features/retrieve/`

**Route:** `/retrieve/:id`

**Features:**
- Automatically fetches password on load
- Shows password with copy/show/hide functionality
- Clear security instructions
- One-time use enforcement
- Error handling for expired/used links

## Logic App Configuration

### Understanding Your Setup

Based on your Cosmos DB screenshot, here's what happens:
1. Logic App writes the approved request directly to Cosmos (PasswordResetRequests1 container)
2. The document has a `ServiceNowTicketNumber` but the Logic App doesn't know the GUID `id`
3. The email notification function accepts `ticketNumber` and looks up the GUID internally
4. The email link uses the GUID: `https://yourapp.com/retrieve/{GUID}`

### Step-by-Step Setup

#### 1. Logic App Updates Cosmos Directly
Your Logic App should:
```
1. Trigger: When approval is received from ServiceNow
2. Parse approval data (includes ServiceNowTicketNumber)
3. Update Cosmos document:
   - Set Status = "Approved"
   - Set GeneratedPasswordHash (encrypted password)
   - Set PasswordRetrievalExpiresAtUtc
   - Add audit entry
```

#### 2. Add Email Notification Step

After updating Cosmos, add:

**Action Type:** HTTP

**Configuration:**
```yaml
Method: POST
URI: https://YOUR_FUNCTION_APP.azurewebsites.net/api/notifications/approval
Headers:
  Content-Type: application/json
  x-functions-key: <YOUR_FUNCTION_KEY>
Body:
  {
    "ticketNumber": "@{triggerBody()?['ServiceNowTicketNumber']}"
  }
```

**Error Handling:** Add a condition to check if the approval was successful before sending the email:
```
Condition: @equals(outputs('Call_ServiceNowApprovalCallback')['statusCode'], 200)
```

#### 3. Get the Function Key

To get the function-level authorization key:

1. Go to Azure Portal
2. Navigate to your Function App
3. Select `SendApprovalNotification` function
4. Click "Function Keys" in the left menu
5. Copy the `default` key or create a new one
6. Use this key in the Logic App `x-functions-key` header

### Full Logic App Workflow

```json
{
  "definition": {
    "$schema": "https://schema.management.azure.com/providers/Microsoft.Logic/schemas/2016-06-01/workflowdefinition.json#",
    "triggers": {
      "ServiceNow_Approval": {
        "type": "HttpWebhook",
        "inputs": {
          "subscribe": { ... },
          "unsubscribe": { ... }
        }
      }
    },
    "actions": {
      "Parse_Approval_Data": {
        "type": "ParseJson",
        "inputs": {
          "content": "@triggerBody()",
          "schema": {
            "type": "object",
            "properties": {
              "requestId": { "type": "string" },
              "approved": { "type": "boolean" },
              "approverEmail": { "type": "string" }
            }
          }
        }
      },
      "Call_ServiceNow_Callback": {
        "type": "Http",
        "runAfter": {
          "Parse_Approval_Data": ["Succeeded"]
        },
        "inputs": {
          "method": "POST",
          "uri": "https://YOUR_FUNCTION_APP.azurewebsites.net/api/servicenow/approval",
          "headers": {
            "Content-Type": "application/json",
            "x-functions-key": "@parameters('FunctionAppKey')"
          },
          "body": {
            "ticketNumber": "@body('Parse_Approval_Data')?['ServiceNowTicketNumber']",
            "approved": "@body('Parse_Approval_Data')?['approved']",
            "approverEmail": "@body('Parse_Approval_Data')?['approverEmail']"
          }
        }
      },
      "Check_Approval_Success": {
        "type": "If",
        "runAfter": {
          "Call_ServiceNow_Callback": ["Succeeded"]
        },
        "expression": {
          "and": [
            {
              "equals": [
                "@outputs('Call_ServiceNow_Callback')['statusCode']",
                200
              ]
            },
            {
              "equals": [
                "@body('Parse_Approval_Data')?['approved']",
                true
              ]
            }
          ]
        },
        "actions": {
          "Send_Notification_Email": {
            "type": "Http",
            "inputs": {
              "method": "POST",
              "uri": "https://YOUR_FUNCTION_APP.azurewebsites.net/api/notifications/approval",
              "headers": {
                "Content-Type": "application/json",
                "x-functions-key": "@parameters('FunctionAppKey')"
              },
              "body": {
                "ticketNumber": "@body('Parse_Approval_Data')?['ServiceNowTicketNumber']"
              }
            }
          }
        }
      }
    }
  }
}
```

## Configuration Required

### 1. Environment Variables

Add to your Function App configuration:

```bash
FRONTEND_BASE_URL=https://yourapp.com  # Production frontend URL
```

### 2. Email Service Configuration

Ensure you have either Azure Communication Services or SendGrid configured:

**Option A: Azure Communication Services**
```bash
AZURE_COMMUNICATION_EMAIL_ENDPOINT=https://your-acs.communication.azure.com/
AZURE_COMMUNICATION_EMAIL_API_KEY=your-api-key
AZURE_COMMUNICATION_EMAIL_FROM=noreply@yourdomain.com
```

**Option B: SendGrid**
```bash
SENDGRID_API_KEY=your-sendgrid-api-key
SENDGRID_FROM_EMAIL=noreply@yourdomain.com
```

### 3. CORS Configuration

Ensure your Function App allows requests from your frontend domain:

```bash
# Azure Portal → Function App → CORS
Allowed Origins:
  - https://yourapp.com
  - http://localhost:4200 (for development)
```

## Testing

### 1. Local Development

1. Start the backend:
   ```bash
   cd backend
   func start
   ```

2. Start the frontend:
   ```bash
   cd frontend
   npm start
   ```

3. Use the Dev Approval Bypass button to approve a request

4. Check the function logs for the email notification output

5. Test the direct link:
   ```
   http://localhost:4200/retrieve/{requestId}
   ```

### 2. Production Testing

1. Submit a real password reset request
2. Have supervisor approve in ServiceNow
3. Check that email is sent to user's secondary email
4. Click the link in the email
5. Verify password is displayed correctly
6. Confirm link becomes invalid after first use

## Security Considerations

1. **One-Time Use:** Password can only be retrieved once - the link expires immediately after use

2. **Time-Limited:** Password retrieval links expire in 10 minutes (configurable via `PASSWORD_TTL_MINUTES`)

3. **Request ID as Token:** The `requestId` itself acts as the security token (GUID format)

4. **No Authentication Required:** The retrieve endpoint doesn't require login, but:
   - Request ID is cryptographically random (GUID)
   - Link is sent only to verified secondary email
   - One-time use prevents sharing/reuse
   - Short expiration window

5. **Audit Trail:** All password retrievals are logged with:
   - Timestamp
   - IP address
   - Request ID

## Troubleshooting

### Email not sent
- Check function logs for errors
- Verify email service configuration
- Ensure user has a secondary email in the user store
- Check email service quotas/limits

### Link doesn't work
- Verify `FRONTEND_BASE_URL` is set correctly
- Check that request is actually approved
- Ensure password has been generated (happens during approval)
- Verify link hasn't expired

### Password already retrieved error
- This is expected if link was already used
- User must submit a new request
- Check audit logs to see when it was retrieved

### CORS errors
- Add frontend domain to Function App CORS settings
- Ensure credentials are included in requests if needed

## Monitoring

Monitor these metrics:
- Email send success rate
- Password retrieval success rate
- Link expiration rate
- Time between approval and retrieval

Use Application Insights queries:
```kql
traces
| where message contains "Approval notification email sent"
| summarize count() by bin(timestamp, 1h)

traces
| where message contains "password_retrieved"
| summarize count() by bin(timestamp, 1h)
```

## Email Template

The email sent to users includes:
- Subject: "Your Password Reset Link - Action Required"
- Direct retrieval link button
- Expiration time (10 minutes)
- Security warnings
- Plain text and HTML versions

Example email:
```
Password Reset Request Approved

Your password reset request for user@company.com has been approved by your supervisor.

Click the button below to retrieve your temporary password:

[Retrieve Password]

⚠️ IMPORTANT:
- This link expires in 10 minutes
- The link can only be used ONCE
- Do not share this link with anyone
- Change your password immediately after logging in
```

## Support

If you encounter issues:
1. Check function logs in Azure Portal
2. Verify all environment variables are set
3. Test with Dev Approval Bypass first
4. Review audit logs in Cosmos DB
5. Check email service dashboard for delivery status


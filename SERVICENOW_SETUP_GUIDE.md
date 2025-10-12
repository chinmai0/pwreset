# ServiceNow Setup Guide for Two-Step Password Reset

This guide details the complete setup required in ServiceNow for the two-step password reset flow. This includes creating the custom table, configuring an integration user, setting up the approval callback, and configuring email notifications.

---

## 🎯 Overview of the Two-Step Flow

The password reset system uses a **two-step flow** where:
1.  **Step 1 (Initial Request)**: A user requests a password reset. Our Azure Function creates a record in your custom ServiceNow table (`u_tt_pwd_rst_req`) for supervisor approval. This initial ticket **does NOT** contain the password retrieval link.
2.  **ServiceNow Approval**: A supervisor reviews the ticket in ServiceNow and approves it. This approval in ServiceNow triggers a **webhook call back to our Azure Function**.
3.  **Step 2 (Password Retrieval Request)**: After approval, the user makes a *second request* to our Azure Function. This triggers the generation of a one-time password and its retrieval link, which is then sent via a *new* ServiceNow notification to the user's secondary email.

---

## 📋 1. Create the Custom ServiceNow Table (`u_tt_pwd_rst_req`)

You need a dedicated table in ServiceNow to store the password reset requests initiated by our application.

1.  Navigate to **System Definition** > **Tables**.
2.  Click **New**.
3.  Fill in the details:
    *   **Label**: `TT Password Reset Request` (or a similar descriptive name)
    *   **Name**: `u_tt_pwd_rst_req` (this is crucial; use exactly this or update the `SERVICENOW_TABLE` setting in our Function App config if you use a different name).
4.  In the **Columns** section, add the following fields:

    | Field Name               | Type      | Max Length | Mandatory | Description                                                              |
    | :----------------------- | :-------- | :--------- | :-------- | :----------------------------------------------------------------------- |
    | `u_tt_status`            | String    | 40         | Yes       | Current status of the request (e.g., "Pending", "Approved", "Rejected")  |
    | `u_tt_request_id`        | String    | 100        | Yes       | Stores the unique ID (GUID) from our Function App for this request       |
    | `u_tt_user_mail`         | String    | 100        | Yes       | User's primary email (who requested the reset)                           |
    | `u_tt_supervisor_mail`   | String    | 100        | Yes       | Supervisor's email (who needs to approve)                                |
    | `u_tt_sec_mail`          | String    | 100        | No        | User's secondary/alternate email (for password link delivery)            |
    | `u_tt_notes`             | String    | 4000       | Yes       | Contains request details, approval token, and later the retrieval link   |
    | `u_tt_requested_at`      | Date/Time | -          | Yes       | UTC timestamp when the request was created                               |

5.  Click **Submit** to create the table.

---

## 🔐 2. Create a Dedicated Integration User in ServiceNow

It's a security best practice to use a non-interactive user account for integrations.

1.  Navigate to **User Administration** > **Users**.
2.  Click **New**.
3.  Fill in required user details (e.g., username, password).
4.  Assign the following roles to this user:
    *   `rest_service`: Allows access to the Table API for creating/updating records.
    *   `itil`: (Optional, but often useful for incident management roles).
    *   **Custom Role (Recommended)**: Create a custom role with explicit `create` and `write` access to your `u_tt_pwd_rst_req` table, and `read` access to the `sys_user` table (if supervisor lookup is needed). Assign this custom role.
5.  **Save** the user.
6.  **Important**: Note down the username and password for this integration user. You will use these in our Azure Function App's configuration (`SERVICENOW_USERNAME` and `SERVICENOW_PASSWORD`).

---

## ➡️ 3. Configure Outbound Webhook for Approval Callback

This step tells ServiceNow to notify our Azure Function App when a supervisor approves a password reset request.

**Webhook Endpoint:**
`POST https://your-function-app.azurewebsites.net/api/servicenow/approval?code=<function_key>`

*   You'll need to get the specific **function key** for the `ServiceNowApprovalCallback` Azure Function once your app is deployed. You can find this in the Azure Portal under your Function App -> Functions -> `ServiceNowApprovalCallback` -> Function Keys.

There are two primary ways to set this up in ServiceNow:

### Option A: Using a Business Rule (Traditional)

1.  Navigate to **System Definition** > **Business Rules**.
2.  Click **New**.
3.  **Name**: `Password Reset Approved Callback to Azure`
4.  **Table**: `TT Password Reset Request [u_tt_pwd_rst_req]`
5.  **When to run**:
    *   `When`: `After`
    *   `Update`: Checked
6.  **Filter Conditions**:
    *   `u_tt_status` `changes to` `Approved`
7.  **Advanced Tab (Script)**:
    Replace the default script with something similar to this (adjust as needed for your ServiceNow version and custom fields):

    ```javascript
    (function executeRule(current, previous /*null when async*/) {

        try {
            var r = new sn_ws.RESTMessageV2();
            r.setEndpoint('https://your-function-app.azurewebsites.net/api/servicenow/approval?code=<your_servicenow_approval_callback_function_key>'); // Replace with your actual Function App URL and Key
            r.setHttpMethod('POST');
            r.setRequestHeader('Content-Type', 'application/json');
            
            // Construct the payload
            var payload = {
                "requestId": current.u_tt_request_id.toString(), // Map to your request ID field
                "approved": true,
                "approverEmail": gs.getUser().getEmail() // Get email of the user who approved
            };
            r.setRequestBody(JSON.stringify(payload));

            var response = r.execute();
            var responseBody = response.getBody();
            var httpStatus = response.getStatusCode();

            gs.info("ServiceNow Approval Callback: Request ID " + current.u_tt_request_id + ", HTTP Status: " + httpStatus + ", Response: " + responseBody);

        } catch (ex) {
            gs.error("ServiceNow Approval Callback Failed: " + ex.getMessage());
        }

    })(current, previous);
    ```

8.  Click **Submit**.

### Option B: Using Flow Designer (Modern, Recommended)

1.  Navigate to **Process Automation** > **Flow Designer**.
2.  Click **New** > **Flow**.
3.  **Name**: `Password Reset Approved Callback to Azure`
4.  **Trigger**:
    *   **Record**: `Updated`
    *   **Table**: `TT Password Reset Request [u_tt_pwd_rst_req]`
    *   **Conditions**: `u_tt_status` `changes to` `Approved`
5.  **Actions**:
    *   Add an action: **Integrations** > **REST** > **REST Message**.
    *   **Connection Alias**: (Leave blank or select appropriate)
    *   **HTTP Method**: `POST`
    *   **Endpoint URL**: `https://your-function-app.azurewebsites.net/api/servicenow/approval?code=<your_servicenow_approval_callback_function_key>` (Replace with your actual Function App URL and Key)
    *   **Request Headers**: Add `Content-Type` with value `application/json`.
    *   **Request Body**:
        *   Select `JSON` for the content type.
        *   In the body field, construct the JSON payload. You can drag and drop data pills from your record to map fields.

            ```json
            {
              "requestId": "{{Trigger->Record->Request ID}}", // Map to your u_tt_request_id field
              "approved": true,
              "approverEmail": "{{gs.getUser().getEmail()}}" // This might require a script step to get the current user's email or define an input
            }
            ```
            (Note: Getting the current user's email directly in Flow Designer JSON might require a preceding "Script" step to prepare the value if it's not directly available as a data pill.)
6.  **Save** and **Activate** the flow.

---

## 📧 4. Configure Email Notifications in ServiceNow

ServiceNow's built-in email notifications will be used for two distinct purposes in our two-step flow:

### Notification 1: Initial Supervisor Approval Request (No Password Link)

This notification is sent to the supervisor when the initial password reset ticket is created by our app.

1.  Navigate to **System Notification** > **Email** > **Notifications**.
2.  Click **New**.
3.  **Name**: `Password Reset Approval Needed`
4.  **Table**: `TT Password Reset Request [u_tt_pwd_rst_req]`
5.  **When to send**:
    *   `Send when`: `Record inserted` (and optionally, `Record updated` if `u_tt_status` is `Pending`)
    *   `Conditions`: (Optional, if you want specific criteria)
6.  **Who will receive**:
    *   Select `Users/Groups in fields`.
    *   Add `Supervisor Mail (u_tt_supervisor_mail)` to the recipients.
7.  **What it will contain**:
    *   **Subject**: `Password Reset Approval Required for ${u_tt_user_mail}`
    *   **Message HTML / Message Text**: Include content from the `u_tt_notes` field, which contains the approval token. **Crucially, ensure you do NOT include any password retrieval links here.**

        Example:
        ```html
        <p>A password reset has been requested for: ${u_tt_user_mail}</p>
        <p>Supervisor: ${u_tt_supervisor_mail}</p>
        <p>Requested at: ${u_tt_requested_at}</p>
        <p>Please review the request and approve in ServiceNow.</p>
        <p>---</p>
        <p><b>Approval Notes:</b></p>
        <p>${u_tt_notes}</p>
        ```

8.  Click **Submit**.

### Notification 2: Password Retrieval Link (After Approval)

This notification is sent to the *user's secondary email* when they make the second request to our app (after supervisor approval). This is where the one-time password retrieval link is delivered.

1.  Navigate to **System Notification** > **Email** > **Notifications**.
2.  Click **New**.
3.  **Name**: `Password Reset Retrieval Link`
4.  **Table**: `TT Password Reset Request [u_tt_pwd_rst_req]`
5.  **When to send**:
    *   `Send when`: `Record updated`
    *   `Conditions`: `u_tt_notes` `changes` (This condition detects when our app updates the notes with the retrieval link, indicating the second step has occurred). You might also add conditions like `u_tt_sec_mail` `is not empty`.
6.  **Who will receive**:
    *   Select `Users/Groups in fields`.
    *   Add `Secondary Mail (u_tt_sec_mail)` to the recipients.
7.  **What it will contain**:
    *   **Subject**: `Your Password Reset Retrieval Link`
    *   **Message HTML / Message Text**: Include the `u_tt_notes` field, which now contains the one-time password retrieval link.

        Example:
        ```html
        <p>Your password reset request for ${u_tt_user_mail} has been approved and your new password is ready.</p>
        <p>Use the link below to retrieve your new password. This link is for one-time use and will expire in 10 minutes.</p>
        <p>---</p>
        <p><b>Password Retrieval Link:</b></p>
        <p>${u_tt_notes}</p>
        <p>---</p>
        <p>If you did not request this, please contact IT support.</p>
        ```

8.  Click **Submit**.

---

## ⚙️ 5. Azure Function App Settings (Review)

Ensure your Azure Function App's configuration (or `local.settings.json` for local development) has these settings correctly defined:

*   **`SERVICENOW_BASE_URL`**: Your ServiceNow instance URL (e.g., `https://dev12345.service-now.com/`)
*   **`SERVICENOW_USERNAME`**: The username of the integration user you created.
*   **`SERVICENOW_PASSWORD`**: The password for the integration user. (Use Azure Key Vault reference in production).
*   **`SERVICENOW_TABLE`**: The name of your custom table (e.g., `u_tt_pwd_rst_req`).
*   **`FUNCTION_APP_BASE_URL`**: The base URL of your deployed Azure Function App (e.g., `https://your-app.azurewebsites.net`). For local, `http://localhost:7071`. This is used to construct the password retrieval link.
*   **`PASSWORD_ENCRYPTION_KEY`**: A 32-byte Base64 encoded key for password encryption. (Use Azure Key Vault reference in production).
*   **`PASSWORD_TTL_MINUTES`**: How long the password retrieval link is valid (default: `10`).
*   **`BYPASS_SUPERVISOR_APPROVAL`**: Set to `"true"` in Development to enable the dev bypass endpoint/button (manual approval). `"false"` for production.

---

## 🧪 6. Testing in ServiceNow

After setting up all the above, thoroughly test the flow:

1.  **Initiate a Reset**:
    *   Use the `POST /api/reset/request` endpoint from your local development environment (or deployed Function App).
    *   Verify that a new record is created in your `u_tt_pwd_rst_req` table in ServiceNow, with status "Pending" and notes containing the approval token (but NO password retrieval link).
    *   Verify that "Notification 1" (Initial Supervisor Approval Request) is sent to the supervisor's email from ServiceNow.

2.  **Simulate Supervisor Approval**:
    *   In ServiceNow, manually change the `u_tt_status` of the created record to "Approved".
    *   Verify that this triggers the **Outbound Webhook** to our Azure Function App. Check our Function App logs for `servicenow_approval_applied` messages.
    *   Verify the status of the request in our Cosmos DB changes from `PendingApproval` to `Approved`.

3.  **Request Password Link**:
    *   Make a *second* call to the `POST /api/reset/request` endpoint for the *same user email*.
    *   Verify our Function App logs show `password_issued_post_approval`.
    *   Verify "Notification 2" (Password Retrieval Link) is sent by ServiceNow to the *user's secondary email*, containing the one-time retrieval URL.

4.  **Retrieve Password**:
    *   Click the link from the secondary email.
    *   Verify `GET /api/reset/{id}/password` successfully returns the password once, then returns a `410 Gone` error on subsequent attempts.

5.  **Test Dev Bypass (Optional, Local Only)**:
    *   Set `BYPASS_SUPERVISOR_APPROVAL="true"` and ensure `AZURE_FUNCTIONS_ENVIRONMENT="Development"`.
    *   After Step 1, click the "Bypass Approval (Dev Only)" button in the frontend (or call `POST /api/dev/approve` with `requestId` and `userEmail`).
    *   Then perform Step 3 to issue the password link.

---

This comprehensive guide should help you set up the ServiceNow integration for the two-step password reset flow.

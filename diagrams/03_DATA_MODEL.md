# Data Model & Container Design

## Container Architecture

```mermaid
erDiagram
    USERS {
        string id PK "Email address"
        string Email
        string EmployeeId
        string SupervisorEmail
        string SecondaryEmail
        string Department
        string FirstName
        string LastName
    }

    PENDING_REQUESTS {
        string id PK "GUID"
        string UserEmail FK "Partition Key"
        string EmployeeId
        string RequestedBy
        datetime RequestedAtUtc
        string ServiceNowTicketNumber "null initially"
        enum Status "PendingApproval"
        string TokenHash "PBKDF2 hashed"
        datetime TokenExpiresAtUtc
        json Approval
        json Audit
    }

    PASSWORD_RESET_REQUESTS {
        string id PK "Same GUID from pending"
        string UserEmail
        string EmployeeId
        string RequestedBy
        datetime RequestedAtUtc
        string ServiceNowTicketNumber FK "Partition Key"
        enum Status "PendingApproval|Approved|Completed|Rejected|Expired"
        string TokenHash
        datetime TokenExpiresAtUtc
        json Approval
        json Audit
        string GeneratedPasswordHash "AES-256-GCM encrypted"
        datetime PasswordGeneratedAtUtc
        datetime PasswordRetrievalExpiresAtUtc
        datetime PasswordRetrievedAtUtc
        string PasswordRetrievedFromIp
    }

    USERS ||--o{ PENDING_REQUESTS : "UserEmail"
    PENDING_REQUESTS ||--|| PASSWORD_RESET_REQUESTS : "migrates to"
```

## Container Partitioning Strategy

### **Users Container**
```
Partition Key: /Email
Purpose: Employee directory lookup
Query Pattern: Point reads by email address

Example Document:
{
  "id": "john.doe@company.com",
  "Email": "john.doe@company.com",
  "EmployeeId": "EMP12345",
  "SupervisorEmail": "jane.manager@company.com",
  "SecondaryEmail": "john.personal@gmail.com"
}
```

### **PendingRequests Container**
```
Partition Key: /UserEmail
Purpose: Temporary storage before ServiceNow ticket
Lifecycle: Short-lived (minutes)
Query Pattern: Latest request per user

Example Document:
{
  "id": "550e8400-e29b-41d4-a716-446655440000",
  "UserEmail": "john.doe@company.com",
  "ServiceNowTicketNumber": null,
  "Status": "PendingApproval",
  "TokenHash": "PBKDF2:100000:salt:hash"
}
```

### **PasswordResetRequests Container**
```
Partition Key: /ServiceNowTicketNumber
Purpose: Long-term storage with ServiceNow integration
Lifecycle: Permanent (audit trail)
Query Pattern: Point reads by ticket number

Example Document:
{
  "id": "550e8400-e29b-41d4-a716-446655440000",
  "UserEmail": "john.doe@company.com",
  "ServiceNowTicketNumber": "INC0001234",
  "Status": "Completed",
  "GeneratedPasswordHash": "AES256:nonce:cipher:tag",
  "PasswordRetrievedAtUtc": "2024-01-15T14:55:00Z"
}
```

## Data Migration Flow

```mermaid
graph TD
    A[User Request] --> B[Create in PendingRequests]
    B --> C{ServiceNow API Call}
    C -->|Success| D[Get Ticket Number]
    C -->|Failure| E[Stay in Pending]
    D --> F[Create in Main Container]
    F --> G[Delete from Pending]
    E --> H[Cross-partition queries needed]
    G --> I[Efficient partition queries]
```

## Security Data Model

### **Token Security**
```
Raw Token: "abc123XYZ789token"
Hashing: PBKDF2-SHA256, 100K iterations
Storage: "PBKDF2:100000:{salt}:{hash}"
Verification: Constant-time comparison
```

### **Password Security**
```
Generation: 16 chars, 4 character classes
Encryption: AES-256-GCM with random nonce
Storage: "AES256:{nonce}:{ciphertext}:{tag}"
Retrieval: One-time decryption only
```

## Audit Trail Schema

```json
{
  "Audit": [
    {
      "TsUtc": "2024-01-15T14:30:00Z",
      "Who": "system|email|ip_address",
      "What": "created|approved|password_generated|retrieved"
    }
  ]
}
```

## Query Patterns

### **Efficient Queries (Within Partition)**
```sql
-- Users lookup
SELECT * FROM Users u WHERE u.Email = @email

-- Pending requests for user  
SELECT * FROM PendingRequests p WHERE p.UserEmail = @email

-- Request by ticket number
SELECT * FROM PasswordResetRequests r WHERE r.ServiceNowTicketNumber = @ticket
```

### **Cross-Partition Queries (Fallback)**
```sql
-- Find request by ID when partition unknown
SELECT * FROM PasswordResetRequests r WHERE r.id = @id

-- Latest request for user in main container
SELECT TOP 1 * FROM PasswordResetRequests r 
WHERE r.UserEmail = @email 
ORDER BY r.RequestedAtUtc DESC
```

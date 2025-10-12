# Comprehensive Flow Diagrams - Password Reset System

## Table of Contents
1. [System Architecture Overview](#system-architecture-overview)
2. [Initial Request Flow](#initial-request-flow)
3. [Approval Process Flow](#approval-process-flow)
4. [Password Generation Flow](#password-generation-flow)
5. [Password Retrieval Flow](#password-retrieval-flow)
6. [Class Interaction Diagrams](#class-interaction-diagrams)
7. [Object State Examples](#object-state-examples)
8. [Error Handling Flows](#error-handling-flows)

## System Architecture Overview

```mermaid
graph TB
    subgraph "Frontend Layer"
        A[Angular SPA]
        A1[VoiceCaptureAndConfirm]
        A2[TicketStepperComponent]
        A3[AppStateService]
    end
    
    subgraph "API Layer (Azure Functions)"
        B[ResetRequest Function]
        B1[ResetPasswordRetrieve Function]
        B2[ServiceNowApprovalCallback Function]
        B3[UsersGet Function]
    end
    
    subgraph "Business Logic Layer"
        C[IResetsStore]
        C1[IUsersStore]
        C2[IPasswordGenerator]
        C3[IPasswordEncryptor]
        C4[ITokenHasher]
    end
    
    subgraph "Data Layer"
        D[(PendingRequests Container)]
        D1[(PasswordResetRequests1 Container)]
        D2[(Users Container)]
    end
    
    subgraph "External Systems"
        E[ServiceNow]
        E1[Azure Logic App]
        E2[Azure Communication Services]
    end
    
    A --> B
    A1 --> B3
    A2 --> B
    B --> C
    B --> C1
    B1 --> C
    B --> C2
    B --> C3
    B --> C4
    C --> D
    C --> D1
    C1 --> D2
    B --> E2
    E --> E1
    E1 --> D1
```

## Initial Request Flow

### Flow Diagram

```mermaid
sequenceDiagram
    participant U as User
    participant F as Frontend (Angular)
    participant RF as ResetRequest Function
    participant US as IUsersStore
    participant RS as IResetsStore
    participant TH as ITokenHasher
    participant SN as ServiceNow
    participant PC as PendingRequests Container
    participant MC as Main Container
    
    U->>F: Enter email via voice/text
    F->>RF: POST /api/reset/request {"userEmail": "john.doe@company.com"}
    
    RF->>US: GetByEmailAsync("john.doe@company.com")
    US-->>RF: User object
    
    Note over RF: Generate approval token
    RF->>TH: Hash("abc123token")
    TH-->>RF: "PBKDF2:100000:salt:hash"
    
    Note over RF: Create reset request
    RF->>PC: CreatePendingAsync(resetRequest)
    PC-->>RF: Created document
    
    RF->>SN: Create ticket (no password link)
    SN-->>RF: {success: true, ticketNumber: "INC0001234"}
    
    Note over RF: Move to main container
    RF->>RS: MoveToMainContainerAsync(resetRequest)
    RS->>MC: CreateAsync(resetRequest)
    RS->>PC: DeletePendingAsync(resetRequest)
    
    RF-->>F: 201 Created {"id": "guid-123", "status": "PendingApproval"}
    F-->>U: "Request submitted, awaiting approval"
```

### Class Interactions

```
ResetRequest Function Dependencies:
├── IUsersStore _users
├── IResetsStore _resets  
├── ITokenHasher _hasher
├── IApprovalNotifier _notifier
├── IPasswordGenerator _passwordGen
├── IPasswordEncryptor _encryptor
├── IConfiguration _cfg
└── ILogger<ResetRequest> _log

Key Methods Called:
1. _users.GetByEmailAsync(email)
2. _hasher.Hash(tokenRaw)
3. _resets.CreatePendingAsync(doc)
4. _notifier.NotifySupervisorAsync(...)
5. _resets.MoveToMainContainerAsync(doc)
```

### Object States

**Initial User Object:**
```json
{
  "id": "john.doe@company.com",
  "Email": "john.doe@company.com",
  "EmployeeId": "EMP12345",
  "SupervisorEmail": "jane.manager@company.com",
  "SecondaryEmail": "john.personal@gmail.com",
  "Department": "Engineering",
  "FirstName": "John",
  "LastName": "Doe"
}
```

**Initial PasswordResetRequest (in PendingRequests):**
```json
{
  "id": "550e8400-e29b-41d4-a716-446655440000",
  "UserEmail": "john.doe@company.com",
  "EmployeeId": "EMP12345",
  "RequestedBy": "john.doe@company.com",
  "RequestedAtUtc": "2024-01-15T14:30:00Z",
  "ServiceNowTicketNumber": null,
  "Status": "PendingApproval",
  "TokenHash": "PBKDF2:100000:mF8x3kL9pQ==:vKGH5j2nR8wZ...",
  "TokenExpiresAtUtc": "2024-01-15T15:00:00Z",
  "Approval": {
    "SupervisorEmail": "jane.manager@company.com",
    "ApprovedAtUtc": null,
    "ApproverIp": null
  },
  "Audit": [
    {
      "TsUtc": "2024-01-15T14:30:00Z",
      "Who": "system",
      "What": "created"
    }
  ],
  "IdempotencyKey": null,
  "GeneratedPasswordHash": null,
  "PasswordGeneratedAtUtc": null,
  "PasswordExpiresAtUtc": null,
  "PasswordRetrievalExpiresAtUtc": null,
  "PasswordRetrievedAtUtc": null,
  "PasswordRetrievedFromIp": null
}
```

**After ServiceNow Ticket Creation (in Main Container):**
```json
{
  "id": "550e8400-e29b-41d4-a716-446655440000",
  "UserEmail": "john.doe@company.com",
  "EmployeeId": "EMP12345",
  "RequestedBy": "john.doe@company.com",
  "RequestedAtUtc": "2024-01-15T14:30:00Z",
  "ServiceNowTicketNumber": "INC0001234",
  "Status": "PendingApproval",
  "TokenHash": "PBKDF2:100000:mF8x3kL9pQ==:vKGH5j2nR8wZ...",
  "TokenExpiresAtUtc": "2024-01-15T15:00:00Z",
  "Approval": {
    "SupervisorEmail": "jane.manager@company.com",
    "ApprovedAtUtc": null,
    "ApproverIp": null
  },
  "Audit": [
    {
      "TsUtc": "2024-01-15T14:30:00Z",
      "Who": "system",
      "What": "created"
    },
    {
      "TsUtc": "2024-01-15T14:31:00Z",
      "Who": "system",
      "What": "servicenow_ticket_created"
    }
  ]
}
```

## Approval Process Flow

### Flow Diagram (Logic App Approval)

```mermaid
sequenceDiagram
    participant S as Supervisor
    participant SN as ServiceNow
    participant LA as Azure Logic App
    participant DB as Cosmos DB (Main Container)
    
    Note over S,SN: Supervisor receives ServiceNow ticket
    S->>SN: Approves ticket INC0001234
    SN->>LA: Webhook trigger (ticket approved)
    
    Note over LA: Logic App processes approval
    LA->>DB: Query by ServiceNowTicketNumber = "INC0001234"
    DB-->>LA: PasswordResetRequest document
    
    LA->>DB: Update document status to "Approved"
    Note over LA: Updates: Status, ApprovedAtUtc, ApproverIp, Audit
    
    DB-->>LA: Document updated successfully
```

### Updated Object After Approval

**PasswordResetRequest (After Logic App Approval):**
```json
{
  "id": "550e8400-e29b-41d4-a716-446655440000",
  "UserEmail": "john.doe@company.com",
  "EmployeeId": "EMP12345",
  "RequestedBy": "john.doe@company.com",
  "RequestedAtUtc": "2024-01-15T14:30:00Z",
  "ServiceNowTicketNumber": "INC0001234",
  "Status": "Approved",
  "TokenHash": "PBKDF2:100000:mF8x3kL9pQ==:vKGH5j2nR8wZ...",
  "TokenExpiresAtUtc": "2024-01-15T15:00:00Z",
  "Approval": {
    "SupervisorEmail": "jane.manager@company.com",
    "ApprovedAtUtc": "2024-01-15T14:45:00Z",
    "ApproverIp": "10.0.0.1"
  },
  "Audit": [
    {
      "TsUtc": "2024-01-15T14:30:00Z",
      "Who": "system",
      "What": "created"
    },
    {
      "TsUtc": "2024-01-15T14:31:00Z",
      "Who": "system",
      "What": "servicenow_ticket_created"
    },
    {
      "TsUtc": "2024-01-15T14:45:00Z",
      "Who": "jane.manager@company.com",
      "What": "approved_by_supervisor"
    }
  ],
  "GeneratedPasswordHash": null,
  "PasswordGeneratedAtUtc": null,
  "PasswordExpiresAtUtc": null,
  "PasswordRetrievalExpiresAtUtc": null,
  "PasswordRetrievedAtUtc": null,
  "PasswordRetrievedFromIp": null
}
```

## Password Generation Flow

### Flow Diagram

```mermaid
sequenceDiagram
    participant U as User
    participant F as Frontend
    participant RF as ResetRequest Function
    participant RS as IResetsStore
    participant PG as IPasswordGenerator
    participant PE as IPasswordEncryptor
    participant ES as IEmailService
    participant DB as Main Container
    
    U->>F: Second request (same email)
    F->>RF: POST /api/reset/request {"userEmail": "john.doe@company.com"}
    
    RF->>RS: GetLatestPendingForUserAsync("john.doe@company.com")
    RS-->>RF: null (not in pending)
    
    RF->>RS: GetLatestForUserInMainAsync("john.doe@company.com")
    RS-->>RF: PasswordResetRequest (Status: "Approved")
    
    Note over RF: Status is "Approved" - generate password
    RF->>PG: GeneratePassword(16)
    PG-->>RF: "Xp9$mK2nQ7!vB8zR"
    
    RF->>PE: Encrypt("Xp9$mK2nQ7!vB8zR")
    PE-->>RF: "AES256:nonce:ciphertext:tag"
    
    Note over RF: Update request with encrypted password
    RF->>RS: ReplaceAsync(updatedRequest)
    RS->>DB: Update document
    
    Note over RF: Generate retrieval link
    RF->>RF: baseUrl + "/api/reset/" + requestId + "/password"
    
    RF->>ES: SendPasswordRetrievalLinkAsync(link, secondary email)
    ES-->>RF: Email sent successfully
    
    RF-->>F: 201 Created {"id": "guid-123", "status": "Approved", "passwordRetrievalExpiresAtUtc": "2024-01-15T15:00:00Z"}
    F-->>U: "Password link sent to secondary email"
```

### Class Interactions

```
Password Generation Dependencies:
├── IPasswordGenerator.GeneratePassword(int length)
│   └── SecurePasswordGenerator
│       ├── Uses cryptographically secure random
│       ├── Ensures character diversity (upper, lower, digits, special)
│       └── Shuffles result to avoid patterns
│
├── IPasswordEncryptor.Encrypt(string plaintext)
│   └── AesPasswordEncryptor
│       ├── Uses AES-256-GCM
│       ├── Generates random 12-byte nonce
│       ├── Creates 16-byte authentication tag
│       └── Returns formatted string: "AES256:nonce:ciphertext:tag"
│
└── IEmailService.SendPasswordRetrievalLinkAsync(...)
    └── AzureCommunicationEmailService
        ├── Creates HTML email with link
        ├── Sets 10-minute expiration warning
        └── Sends to user's secondary email
```

### Updated Object After Password Generation

**PasswordResetRequest (With Generated Password):**
```json
{
  "id": "550e8400-e29b-41d4-a716-446655440000",
  "UserEmail": "john.doe@company.com",
  "EmployeeId": "EMP12345",
  "RequestedBy": "john.doe@company.com",
  "RequestedAtUtc": "2024-01-15T14:30:00Z",
  "ServiceNowTicketNumber": "INC0001234",
  "Status": "Approved",
  "TokenHash": "PBKDF2:100000:mF8x3kL9pQ==:vKGH5j2nR8wZ...",
  "TokenExpiresAtUtc": "2024-01-15T15:00:00Z",
  "Approval": {
    "SupervisorEmail": "jane.manager@company.com",
    "ApprovedAtUtc": "2024-01-15T14:45:00Z",
    "ApproverIp": "10.0.0.1"
  },
  "Audit": [
    {
      "TsUtc": "2024-01-15T14:30:00Z",
      "Who": "system",
      "What": "created"
    },
    {
      "TsUtc": "2024-01-15T14:31:00Z",
      "Who": "system",
      "What": "servicenow_ticket_created"
    },
    {
      "TsUtc": "2024-01-15T14:45:00Z",
      "Who": "jane.manager@company.com",
      "What": "approved_by_supervisor"
    },
    {
      "TsUtc": "2024-01-15T14:50:00Z",
      "Who": "system",
      "What": "password_issued_post_approval"
    }
  ],
  "GeneratedPasswordHash": "AES256:mF8x3kL9pQ==:7j2nR8wZvKGH5x3m9L==:pQ4kF7nM2x8Z==",
  "PasswordGeneratedAtUtc": "2024-01-15T14:50:00Z",
  "PasswordExpiresAtUtc": "2024-04-15T14:50:00Z",
  "PasswordRetrievalExpiresAtUtc": "2024-01-15T15:00:00Z",
  "PasswordRetrievedAtUtc": null,
  "PasswordRetrievedFromIp": null
}
```

### Generated Link Example

**Email Content:**
```html
Subject: Password Reset - Retrieval Link

Dear John Doe,

Your password reset request has been approved. Click the link below to view your new password:

https://pwreset-prod.azurewebsites.net/api/reset/550e8400-e29b-41d4-a716-446655440000/password

⚠️ Important:
- This link expires in 10 minutes (at 3:00 PM UTC)
- The password can only be viewed ONCE
- Do not share this link with anyone

If you did not request this password reset, please contact IT immediately.
```

## Password Retrieval Flow

### Flow Diagram

```mermaid
sequenceDiagram
    participant U as User
    participant B as Browser
    participant PR as ResetPasswordRetrieve Function
    participant RS as IResetsStore
    participant PE as IPasswordEncryptor
    participant DB as Main Container
    
    U->>B: Clicks email link
    B->>PR: GET /api/reset/{id}/password
    
    PR->>RS: GetByIdAsync("550e8400-e29b-41d4-a716-446655440000")
    RS->>DB: Cross-partition query by id
    DB-->>RS: PasswordResetRequest document
    RS-->>PR: PasswordResetRequest object
    
    Note over PR: Validate request
    alt Password not generated
        PR-->>B: 400 Bad Request "No password available"
    else Link expired
        PR-->>B: 410 Gone "Password retrieval link has expired"
    else Already retrieved
        PR-->>B: 410 Gone "Password has already been retrieved"
    else Valid request
        PR->>PE: Decrypt("AES256:nonce:ciphertext:tag")
        PE-->>PR: "Xp9$mK2nQ7!vB8zR"
        
        Note over PR: Mark as retrieved IMMEDIATELY
        PR->>PR: Update document state
        PR->>RS: ReplaceAsync(updatedDocument)
        RS->>DB: Update with retrieved timestamp
        
        PR-->>B: 200 OK {"password": "Xp9$mK2nQ7!vB8zR"}
    end
    
    B-->>U: Display password
```

### Class Interactions

```
ResetPasswordRetrieve Function:
├── Dependencies:
│   ├── IResetsStore _resets
│   ├── IPasswordEncryptor _encryptor
│   └── ILogger<ResetPasswordRetrieve> _log
│
├── Validation Chain:
│   ├── Check if request exists
│   ├── Check if password was generated
│   ├── Check if link has expired
│   └── Check if already retrieved
│
├── Decryption Process:
│   ├── Extract encrypted password from GeneratedPasswordHash
│   ├── Call _encryptor.Decrypt(encryptedPassword)
│   └── Handle decryption failures gracefully
│
└── Security Measures:
    ├── Mark as retrieved BEFORE returning password
    ├── Log IP address for audit trail
    ├── Set cache prevention headers
    └── Change status to "Completed"
```

### Final Object State After Retrieval

**PasswordResetRequest (After Password Retrieved):**
```json
{
  "id": "550e8400-e29b-41d4-a716-446655440000",
  "UserEmail": "john.doe@company.com",
  "EmployeeId": "EMP12345",
  "RequestedBy": "john.doe@company.com",
  "RequestedAtUtc": "2024-01-15T14:30:00Z",
  "ServiceNowTicketNumber": "INC0001234",
  "Status": "Completed",
  "TokenHash": "PBKDF2:100000:mF8x3kL9pQ==:vKGH5j2nR8wZ...",
  "TokenExpiresAtUtc": "2024-01-15T15:00:00Z",
  "Approval": {
    "SupervisorEmail": "jane.manager@company.com",
    "ApprovedAtUtc": "2024-01-15T14:45:00Z",
    "ApproverIp": "10.0.0.1"
  },
  "Audit": [
    {
      "TsUtc": "2024-01-15T14:30:00Z",
      "Who": "system",
      "What": "created"
    },
    {
      "TsUtc": "2024-01-15T14:31:00Z",
      "Who": "system",
      "What": "servicenow_ticket_created"
    },
    {
      "TsUtc": "2024-01-15T14:45:00Z",
      "Who": "jane.manager@company.com",
      "What": "approved_by_supervisor"
    },
    {
      "TsUtc": "2024-01-15T14:50:00Z",
      "Who": "system",
      "What": "password_issued_post_approval"
    },
    {
      "TsUtc": "2024-01-15T14:55:00Z",
      "Who": "192.168.1.100",
      "What": "password_retrieved_completed"
    }
  ],
  "GeneratedPasswordHash": "AES256:mF8x3kL9pQ==:7j2nR8wZvKGH5x3m9L==:pQ4kF7nM2x8Z==",
  "PasswordGeneratedAtUtc": "2024-01-15T14:50:00Z",
  "PasswordExpiresAtUtc": "2024-04-15T14:50:00Z",
  "PasswordRetrievalExpiresAtUtc": "2024-01-15T15:00:00Z",
  "PasswordRetrievedAtUtc": "2024-01-15T14:55:00Z",
  "PasswordRetrievedFromIp": "192.168.1.100"
}
```

### HTTP Response Example

**Successful Password Retrieval Response:**
```http
HTTP/1.1 200 OK
Content-Type: application/json
Cache-Control: no-store, no-cache, must-revalidate, private
Pragma: no-cache
X-Content-Type-Options: nosniff

{
  "password": "Xp9$mK2nQ7!vB8zR"
}
```

## Class Interaction Diagrams

### Core Service Dependencies

```mermaid
classDiagram
    class ResetRequest {
        -IUsersStore _users
        -IResetsStore _resets
        -ITokenHasher _hasher
        -IPasswordGenerator _passwordGen
        -IPasswordEncryptor _encryptor
        -IApprovalNotifier _notifier
        -IEmailService _emailService
        -IConfiguration _cfg
        +Run(HttpRequestData) Task~HttpResponseData~
        +ValidateUser(string email) Task~User~
        +CreateResetRequest(User user) Task~PasswordResetRequest~
        +GeneratePassword(PasswordResetRequest request) Task~void~
    }

    class IUsersStore {
        <<interface>>
        +GetByEmailAsync(string email) Task~User~
    }

    class IResetsStore {
        <<interface>>
        +CreatePendingAsync(PasswordResetRequest doc) Task~PasswordResetRequest~
        +GetLatestPendingForUserAsync(string email) Task~PasswordResetRequest~
        +GetLatestForUserInMainAsync(string email) Task~PasswordResetRequest~
        +ReplaceAsync(PasswordResetRequest doc) Task~PasswordResetRequest~
        +MoveToMainContainerAsync(PasswordResetRequest doc) Task~PasswordResetRequest~
    }

    class IPasswordGenerator {
        <<interface>>
        +GeneratePassword(int length) string
    }

    class IPasswordEncryptor {
        <<interface>>
        +Encrypt(string plaintext) string
        +Decrypt(string encrypted) string
    }

    class ITokenHasher {
        <<interface>>
        +Hash(string token) string
        +Verify(string token, string hash) bool
    }

    class PasswordResetRequest {
        +string Id
        +string UserEmail
        +string ServiceNowTicketNumber
        +ResetStatus Status
        +string TokenHash
        +DateTime TokenExpiresAtUtc
        +ApprovalInfo Approval
        +List~AuditEntry~ Audit
        +string GeneratedPasswordHash
        +DateTime PasswordRetrievalExpiresAtUtc
        +DateTime PasswordRetrievedAtUtc
    }

    ResetRequest --> IUsersStore
    ResetRequest --> IResetsStore
    ResetRequest --> IPasswordGenerator
    ResetRequest --> IPasswordEncryptor
    ResetRequest --> ITokenHasher
    IResetsStore --> PasswordResetRequest
    IUsersStore --> User
```

### Security Layer Dependencies

```mermaid
classDiagram
    class AesPasswordEncryptor {
        -byte[] _key
        -const int NonceSize = 12
        -const int TagSize = 16
        +string Encrypt(string plaintext)
        +string Decrypt(string encrypted)
        -AesGcm CreateAesGcm()
    }

    class SecurePasswordGenerator {
        -const string UpperCase
        -const string LowerCase
        -const string Digits
        -const string SpecialChars
        +string GeneratePassword(int length)
        -char GetRandomChar(string charset)
        -string Shuffle(string input)
    }

    class Pbkdf2TokenHasher {
        -const int Iterations = 100000
        -const int SaltBytes = 16
        -const int KeyBytes = 32
        +string Hash(string token)
        +bool Verify(string token, string hash)
    }

    class IPasswordEncryptor {
        <<interface>>
        +string Encrypt(string plaintext)
        +string Decrypt(string encrypted)
    }

    class IPasswordGenerator {
        <<interface>>
        +string GeneratePassword(int length)
    }

    class ITokenHasher {
        <<interface>>
        +string Hash(string token)
        +bool Verify(string token, string hash)
    }

    AesPasswordEncryptor ..|> IPasswordEncryptor
    SecurePasswordGenerator ..|> IPasswordGenerator
    Pbkdf2TokenHasher ..|> ITokenHasher
```

### Data Layer Dependencies

```mermaid
classDiagram
    class CosmosFactory {
        -CosmosClient _client
        +Container Users
        +Container PendingResets
        +Container Resets
        +CosmosFactory(IConfiguration cfg)
        +ValueTask DisposeAsync()
    }

    class ResetsStore {
        -Container _pendingResets
        -Container _resets
        +Task~PasswordResetRequest~ CreatePendingAsync()
        +Task~PasswordResetRequest~ GetLatestPendingForUserAsync()
        +Task~PasswordResetRequest~ CreateAsync()
        +Task~PasswordResetRequest~ GetByIdAsync()
        +Task~PasswordResetRequest~ MoveToMainContainerAsync()
    }

    class UsersStore {
        -Container _users
        +Task~User~ GetByEmailAsync(string email)
    }

    class ICosmosFactory {
        <<interface>>
        +Container Users
        +Container PendingResets
        +Container Resets
    }

    class IResetsStore {
        <<interface>>
        +Task~PasswordResetRequest~ CreatePendingAsync()
        +Task~PasswordResetRequest~ GetLatestPendingForUserAsync()
        +Task~PasswordResetRequest~ CreateAsync()
        +Task~PasswordResetRequest~ GetByIdAsync()
    }

    class IUsersStore {
        <<interface>>
        +Task~User~ GetByEmailAsync(string email)
    }

    CosmosFactory ..|> ICosmosFactory
    ResetsStore ..|> IResetsStore
    UsersStore ..|> IUsersStore
    ResetsStore --> ICosmosFactory
    UsersStore --> ICosmosFactory
```

## Object State Examples

### User Object Lifecycle

**User (Static Reference Data):**
```json
{
  "id": "john.doe@company.com",
  "Email": "john.doe@company.com",
  "EmployeeId": "EMP12345",
  "SupervisorEmail": "jane.manager@company.com",
  "SecondaryEmail": "john.personal@gmail.com",
  "Department": "Engineering",
  "FirstName": "John",
  "LastName": "Doe"
}
```

### PasswordResetRequest State Transitions

**State 1: Initial Creation (PendingRequests Container)**
```json
{
  "id": "550e8400-e29b-41d4-a716-446655440000",
  "UserEmail": "john.doe@company.com",
  "ServiceNowTicketNumber": null,
  "Status": "PendingApproval",
  "TokenHash": "PBKDF2:100000:mF8x3kL9pQ==:vKGH5j2nR8wZ...",
  "GeneratedPasswordHash": null,
  "Audit": [
    {"TsUtc": "2024-01-15T14:30:00Z", "Who": "system", "What": "created"}
  ]
}
```

**State 2: After ServiceNow Ticket (Main Container)**
```json
{
  "id": "550e8400-e29b-41d4-a716-446655440000",
  "ServiceNowTicketNumber": "INC0001234",
  "Status": "PendingApproval",
  "Audit": [
    {"TsUtc": "2024-01-15T14:30:00Z", "Who": "system", "What": "created"},
    {"TsUtc": "2024-01-15T14:31:00Z", "Who": "system", "What": "servicenow_ticket_created"}
  ]
}
```

**State 3: After Approval (Logic App Update)**
```json
{
  "Status": "Approved",
  "Approval": {
    "SupervisorEmail": "jane.manager@company.com",
    "ApprovedAtUtc": "2024-01-15T14:45:00Z",
    "ApproverIp": "10.0.0.1"
  },
  "Audit": [
    {"TsUtc": "2024-01-15T14:30:00Z", "Who": "system", "What": "created"},
    {"TsUtc": "2024-01-15T14:31:00Z", "Who": "system", "What": "servicenow_ticket_created"},
    {"TsUtc": "2024-01-15T14:45:00Z", "Who": "jane.manager@company.com", "What": "approved_by_supervisor"}
  ]
}
```

**State 4: After Password Generation**
```json
{
  "Status": "Approved",
  "GeneratedPasswordHash": "AES256:mF8x3kL9pQ==:7j2nR8wZvKGH5x3m9L==:pQ4kF7nM2x8Z==",
  "PasswordGeneratedAtUtc": "2024-01-15T14:50:00Z",
  "PasswordRetrievalExpiresAtUtc": "2024-01-15T15:00:00Z",
  "Audit": [
    {"TsUtc": "2024-01-15T14:30:00Z", "Who": "system", "What": "created"},
    {"TsUtc": "2024-01-15T14:31:00Z", "Who": "system", "What": "servicenow_ticket_created"},
    {"TsUtc": "2024-01-15T14:45:00Z", "Who": "jane.manager@company.com", "What": "approved_by_supervisor"},
    {"TsUtc": "2024-01-15T14:50:00Z", "Who": "system", "What": "password_issued_post_approval"}
  ]
}
```

**State 5: After Password Retrieved (Final State)**
```json
{
  "Status": "Completed",
  "GeneratedPasswordHash": "AES256:mF8x3kL9pQ==:7j2nR8wZvKGH5x3m9L==:pQ4kF7nM2x8Z==",
  "PasswordRetrievedAtUtc": "2024-01-15T14:55:00Z",
  "PasswordRetrievedFromIp": "192.168.1.100",
  "Audit": [
    {"TsUtc": "2024-01-15T14:30:00Z", "Who": "system", "What": "created"},
    {"TsUtc": "2024-01-15T14:31:00Z", "Who": "system", "What": "servicenow_ticket_created"},
    {"TsUtc": "2024-01-15T14:45:00Z", "Who": "jane.manager@company.com", "What": "approved_by_supervisor"},
    {"TsUtc": "2024-01-15T14:50:00Z", "Who": "system", "What": "password_issued_post_approval"},
    {"TsUtc": "2024-01-15T14:55:00Z", "Who": "192.168.1.100", "What": "password_retrieved_completed"}
  ]
}
```

### Configuration Objects

**IConfiguration Values Used:**
```json
{
  "TOKEN_TTL_MINUTES": "30",
  "PASSWORD_TTL_MINUTES": "10",
  "PASSWORD_EXPIRY_DAYS": "90",
  "BYPASS_SUPERVISOR_APPROVAL": "false",
  "FUNCTION_APP_BASE_URL": "https://pwreset-prod.azurewebsites.net",
  "PASSWORD_ENCRYPTION_KEY": "YourBase64EncodedKeyHere==",
  "COSMOS_CONNECTION_STRING": "AccountEndpoint=https://...",
  "COSMOS_DB": "PasswordResetDB",
  "COSMOS_USERS_CONTAINER": "Users",
  "COSMOS_RESETS_PENDING_CONTAINER": "PendingRequests",
  "COSMOS_RESETS_CONTAINER": "PasswordResetRequests1"
}
```

## Error Handling Flows

### Container Migration Error Handling

```mermaid
sequenceDiagram
    participant RF as ResetRequest Function
    participant RS as IResetsStore
    participant PC as PendingRequests Container
    participant MC as Main Container
    
    RF->>RS: ReplaceAsync(document)
    RS->>PC: Try to replace in pending container
    PC-->>RS: 404 NotFound (document moved)
    
    Note over RS: Handle container migration race condition
    RS->>RS: GetByIdAsync(id) - cross-partition query
    RS->>MC: Find document in main container
    MC-->>RS: Document found
    
    Note over RS: Apply updates to refreshed document
    RS->>RS: Copy changes from original to refreshed
    RS->>MC: ReplaceAsync(refreshedDocument)
    MC-->>RS: Success
    RS-->>RF: Updated document
```

### Password Retrieval Error Scenarios

```mermaid
graph TD
    A[GET /api/reset/{id}/password] --> B{Document Exists?}
    B -->|No| C[404 Not Found]
    B -->|Yes| D{Password Generated?}
    D -->|No| E[400 Bad Request<br/>"No password available"]
    D -->|Yes| F{Link Expired?}
    F -->|Yes| G[410 Gone<br/>"Link has expired"]
    F -->|No| H{Already Retrieved?}
    H -->|Yes| I[410 Gone<br/>"Already retrieved"]
    H -->|No| J{Decryption Success?}
    J -->|No| K[500 Internal Server Error<br/>"Decryption failed"]
    J -->|Yes| L[Mark as Retrieved]
    L --> M[200 OK with Password]
```

### Bypass Flow Diagram

```mermaid
sequenceDiagram
    participant U as User
    participant RF as ResetRequest Function
    participant RS as IResetsStore
    
    Note over RF: Dev mode + BYPASS_SUPERVISOR_APPROVAL = true
    
    U->>RF: First request
    RF->>RS: CreatePendingAsync(request with PendingApproval)
    RF-->>U: 201 Created {"status": "PendingApproval"}
    
    U->>UI: Click "Bypass Approval (Dev Only)" button
    UI->>RF: POST /api/dev/approve { requestId, userEmail }
    RF->>RS: Mark as Approved, add audit entry
    
    Note over RF: Continue with password generation
    RF->>RF: Generate and encrypt password
    RF->>RS: ReplaceAsync(request with password)
    RF-->>U: 201 Created {"status": "Approved", "passwordRetrievalExpiresAtUtc": "..."}
```

### ServiceNow Integration Error Handling

```mermaid
graph TD
    A[Create ServiceNow Ticket] --> B{API Call Success?}
    B -->|No| C[Log Error<br/>Continue Without Ticket]
    B -->|Yes| D{Ticket Number Returned?}
    D -->|No| E[Keep in Pending Container<br/>Log Warning]
    D -->|Yes| F[Move to Main Container<br/>Store Ticket Number]
    
    C --> G[Request Stays in Pending]
    E --> G
    F --> H[Request in Main Container]
    
    G --> I[Cross-partition queries needed]
    H --> J[Efficient partition-key queries]
```

### Complete Error Response Examples

**Request Not Found:**
```http
HTTP/1.1 404 Not Found
Content-Type: application/json

{
  "error": "Request not found"
}
```

**Password Already Retrieved:**
```http
HTTP/1.1 410 Gone
Content-Type: application/json

{
  "error": "Password has already been retrieved"
}
```

**Link Expired:**
```http
HTTP/1.1 410 Gone
Content-Type: application/json

{
  "error": "Password retrieval link has expired"
}
```

**Decryption Failed:**
```http
HTTP/1.1 500 Internal Server Error
Content-Type: application/json

{
  "error": "Failed to decrypt password"
}
```

**Request Not Approved Yet:**
```http
HTTP/1.1 409 Conflict
Content-Type: application/json

{
  "error": "Request not approved yet"
}
```

### Security Object Examples

**Token Generation Example:**
```
Raw Token: "abc123XYZ789token"
Salt: [16 random bytes] -> "mF8x3kL9pQ4j2nR8=="
Hash: PBKDF2-SHA256(token + salt, 100000 iterations)
Stored: "PBKDF2:100000:mF8x3kL9pQ4j2nR8==:vKGH5j2nR8wZpQ7xM..."
```

**Password Generation Example:**
```
Generated: "Xp9$mK2nQ7!vB8zR"
├── Upper: X, Q, B, R
├── Lower: p, m, n, v, z
├── Digits: 9, 2, 7, 8
└── Special: $, !, 

Nonce: [12 random bytes] -> "mF8x3kL9pQ=="
Ciphertext: [encrypted password] -> "7j2nR8wZvKGH5x3m9L=="
Auth Tag: [16 bytes] -> "pQ4kF7nM2x8Z=="
Stored: "AES256:mF8x3kL9pQ==:7j2nR8wZvKGH5x3m9L==:pQ4kF7nM2x8Z=="
```

### Container Partition Strategy

**PendingRequests Container:**
```
Partition Key: /UserEmail
Document ID: GUID
Query Pattern: SELECT * FROM c WHERE c.UserEmail = @email

Example Partition: "john.doe@company.com"
├── Document 1: 550e8400-e29b-41d4-a716-446655440000
├── Document 2: 660f9511-f3ac-52e5-b827-557766551111
└── Document 3: 770g0622-04bd-63f6-c938-668877662222
```

**PasswordResetRequests1 Container:**
```
Partition Key: /ServiceNowTicketNumber
Document ID: Same GUID from PendingRequests
Query Pattern: SELECT * FROM c WHERE c.ServiceNowTicketNumber = @ticket

Example Partition: "INC0001234"
├── Document 1: 550e8400-e29b-41d4-a716-446655440000
├── Document 2: 880h1733-15ce-74g7-d049-779988773333
└── Document 3: 990i2844-26df-85h8-e150-880099884444
```

### Complete Timing Example

**Real-World Timeline:**
```
14:30:00 - User submits first request
14:30:01 - Document created in PendingRequests
14:30:02 - ServiceNow API called
14:30:05 - ServiceNow ticket INC0001234 created
14:30:06 - Document moved to Main container
14:30:07 - Response sent to user: "PendingApproval"

14:45:00 - Supervisor approves in ServiceNow
14:45:01 - Logic App triggered by webhook
14:45:02 - Logic App updates Cosmos DB
14:45:03 - Document status changed to "Approved"

14:50:00 - User submits second request
14:50:01 - System finds approved request
14:50:02 - Password generated: "Xp9$mK2nQ7!vB8zR"
14:50:03 - Password encrypted with AES-256-GCM
14:50:04 - Document updated with encrypted password
14:50:05 - Email sent with retrieval link
14:50:06 - Response: "Approved" with expiry 15:00:00

14:55:00 - User clicks email link
14:55:01 - Password decrypted and returned
14:55:02 - Document marked as "Completed"
14:55:03 - Audit trail updated with IP address

15:00:01 - Any subsequent link clicks return 410 Gone
```

This comprehensive flow documentation provides complete visibility into the system's behavior, object states, error conditions, and security measures across all scenarios
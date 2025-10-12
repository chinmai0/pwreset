# Business Process Flow

## Two-Step Password Reset Flow

```mermaid
sequenceDiagram
    participant User
    participant Frontend
    participant ResetAPI
    participant CosmosDB
    participant ServiceNow
    participant LogicApp
    participant EmailService
    participant Supervisor

    Note over User,Supervisor: Step 1: Initial Request
    User->>Frontend: Enter email (voice/text)
    Frontend->>ResetAPI: POST /api/reset/request
    ResetAPI->>CosmosDB: Create request (PendingApproval)
    ResetAPI->>ServiceNow: Create approval ticket
    ServiceNow-->>ResetAPI: Ticket created
    ResetAPI->>CosmosDB: Move to main container
    ResetAPI-->>User: "Request submitted, awaiting approval"

    Note over User,Supervisor: Approval Process
    ServiceNow->>Supervisor: Notify supervisor
    Supervisor->>ServiceNow: Approve/Reject request
    ServiceNow->>LogicApp: Webhook trigger
    LogicApp->>CosmosDB: Update status to "Approved"

    Note over User,Supervisor: Step 2: Password Generation
    User->>Frontend: Second request (same email)
    Frontend->>ResetAPI: POST /api/reset/request
    ResetAPI->>CosmosDB: Find approved request
    ResetAPI->>ResetAPI: Generate + encrypt password
    ResetAPI->>CosmosDB: Store encrypted password
    ResetAPI->>EmailService: Send retrieval link
    EmailService->>User: Email with 10-minute link
    ResetAPI-->>User: "Password link sent"

    Note over User,Supervisor: Password Retrieval
    User->>ResetAPI: GET /api/reset/{id}/password
    ResetAPI->>CosmosDB: Decrypt password
    ResetAPI->>CosmosDB: Mark as completed
    ResetAPI-->>User: Return plaintext password
```

## Critical Business Rules

### **Two-Step Requirement**
- First request creates approval workflow
- Second request (post-approval) generates password
- Prevents unauthorized password generation

### **Security Gates**
1. **Supervisor Approval**: Required before password generation
2. **Time Limits**: 10-minute retrieval window
3. **One-Time Use**: Password link expires after single access
4. **Audit Trail**: Complete activity logging

### **Bypass Mode (Development)**
```mermaid
graph TD
    A[First Request] --> B[Create Pending Request]
    B --> C[Second Request]
    C --> D{Bypass Enabled?}
    D -->|Yes| E[Auto-Approve]
    D -->|No| F[Wait for Supervisor]
    E --> G[Generate Password]
    F --> H[Logic App Approval]
    H --> G
    G --> I[Send Email Link]
```

## Status Transitions

```mermaid
stateDiagram-v2
    [*] --> PendingApproval: Initial Request
    PendingApproval --> Approved: Supervisor/Auto Approval
    PendingApproval --> Rejected: Supervisor Rejection
    PendingApproval --> Expired: Token Timeout
    Approved --> Completed: Password Retrieved
    Approved --> Expired: Link Timeout
    Rejected --> [*]
    Expired --> [*]
    Completed --> [*]
```

## Error Handling

### **Critical Failure Points**
- ServiceNow API unavailable → Continue without ticket
- Email service failure → Log error, continue flow
- Container migration conflict → Retry with cross-partition query
- Password retrieval timeout → Return 410 Gone

### **Recovery Mechanisms**
- Automatic fallback queries
- Non-blocking external service calls
- Graceful degradation patterns
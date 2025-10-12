# System Architecture Overview

## High-Level Architecture

```mermaid
graph TB
    subgraph "Frontend Layer"
        UI[Angular SPA<br/>Voice + Email Input]
    end
    
    subgraph "API Gateway Layer"
        AF[Azure Functions<br/>HTTP Triggers]
    end
    
    subgraph "Business Logic Layer"
        BL[Reset Request Handler<br/>Password Generator<br/>Security Services]
    end
    
    subgraph "Data Layer"
        PC[(PendingRequests<br/>Container)]
        MC[(PasswordResetRequests<br/>Container)]
        UC[(Users<br/>Container)]
    end
    
    subgraph "External Systems"
        SN[ServiceNow<br/>Approval Workflow]
        LA[Azure Logic App<br/>Webhook Handler]
        EMAIL[Azure Communication<br/>Email Service]
    end
    
    UI --> AF
    AF --> BL
    BL --> PC
    BL --> MC
    BL --> UC
    BL --> EMAIL
    AF --> SN
    SN --> LA
    LA --> MC
```

## Key Components

### **Frontend Layer**
- **Angular SPA**: Voice recognition + email input interface
- **State Management**: Session-based request tracking

### **API Gateway Layer**
- **Azure Functions**: Serverless HTTP endpoints
  - `POST /api/reset/request` - Initiate/Generate password
  - `GET /api/reset/{id}/password` - Retrieve password (one-time)

### **Business Logic Layer**
- **Request Handler**: Two-step flow orchestration
- **Security Services**: AES-256-GCM encryption, PBKDF2 hashing
- **Password Generator**: 16-character cryptographically secure passwords

### **Data Layer**
- **Two-Container Strategy**: 
  - Pending container (partition: UserEmail)
  - Main container (partition: ServiceNowTicketNumber)
- **Users Container**: Employee directory with supervisor relationships

### **External Systems**
- **ServiceNow**: Supervisor approval workflow
- **Logic App**: Direct Cosmos DB updates on approval
- **Email Service**: Password retrieval link delivery

## Security Architecture

```mermaid
graph LR
    subgraph "Security Layers"
        A[Request Validation] --> B[Token Hashing<br/>PBKDF2]
        B --> C[Password Encryption<br/>AES-256-GCM]
        C --> D[One-Time Retrieval<br/>TTL: 10 minutes]
        D --> E[Audit Trail<br/>IP + Timestamp]
    end
```

## Data Flow Summary

1. **Request Creation** → PendingRequests Container
2. **ServiceNow Integration** → Move to Main Container  
3. **Logic App Approval** → Status = Approved
4. **Password Generation** → Encrypted storage + Email link
5. **One-Time Retrieval** → Decrypt + Mark completed
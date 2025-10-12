# Security Architecture

## Security Layers Overview

```mermaid
graph TB
    subgraph "Input Security Layer"
        A1[Email Validation<br/>Regex + Length Check]
        A2[User Existence<br/>Directory Lookup]
        A3[Rate Limiting<br/>Per User/IP]
    end
    
    subgraph "Authentication & Authorization"
        B1[Approval Token<br/>PBKDF2 Hashing]
        B2[Supervisor Approval<br/>ServiceNow Workflow]
        B3[Request Ownership<br/>Email Verification]
    end
    
    subgraph "Data Protection Layer"
        C1[Password Generation<br/>Cryptographically Secure]
        C2[AES-256-GCM<br/>Encryption at Rest]
        C3[Time-based Access<br/>TTL Controls]
    end
    
    subgraph "Runtime Security"
        D1[One-Time Retrieval<br/>Immediate Expiration]
        D2[IP Address Logging<br/>Audit Trail]
        D3[Secure Headers<br/>Cache Prevention]
    end
    
    A1 --> B1
    A2 --> B2
    A3 --> B3
    B1 --> C1
    B2 --> C2
    B3 --> C3
    C1 --> D1
    C2 --> D2
    C3 --> D3
```

## Cryptographic Implementation

### **Password Security Pipeline**

```mermaid
graph LR
    A[Raw Password<br/>"Xp9$mK2nQ7!vB8zR"] --> B[AES-256-GCM<br/>Encryption]
    B --> C[Random Nonce<br/>12 bytes]
    B --> D[Auth Tag<br/>16 bytes]
    C --> E[Encrypted Storage<br/>"AES256:nonce:cipher:tag"]
    D --> E
    E --> F[One-Time Decryption<br/>Mark as Retrieved]
```

### **Token Security Pipeline**

```mermaid
graph LR
    A[Raw Token<br/>"abc123token"] --> B[PBKDF2-SHA256<br/>100K Iterations]
    B --> C[Random Salt<br/>16 bytes]
    B --> D[Hash Output<br/>32 bytes]
    C --> E[Stored Hash<br/>"PBKDF2:100000:salt:hash"]
    D --> E
    E --> F[Constant-Time<br/>Verification]
```

## Security Controls Matrix

| **Threat** | **Control** | **Implementation** |
|------------|-------------|-------------------|
| Unauthorized Access | Multi-step approval | ServiceNow + Supervisor |
| Token Replay | Time-based expiry | 30-minute token TTL |
| Password Interception | Strong encryption | AES-256-GCM with auth |
| Link Sharing | One-time use | Immediate expiration |
| Brute Force | Rate limiting | Per-user request limits |
| Data Leakage | Audit logging | IP + timestamp tracking |

## Time-based Security Gates

```mermaid
gantt
    title Security Timeline (30 minutes max)
    dateFormat X
    axisFormat %M min
    
    section Token Lifecycle
    Token Valid      :0, 30
    
    section Password Lifecycle  
    Password Generated    :15, 25
    Retrieval Window     :15, 25
    
    section Security Events
    Request Created      :milestone, 0, 0
    Supervisor Approval  :milestone, 15, 0
    Password Encrypted   :milestone, 15, 0
    Link Expires        :milestone, 25, 0
    Token Expires       :milestone, 30, 0
```

## Encryption Standards

### **AES-256-GCM Configuration**
```
Algorithm: AES-256-GCM (Galois/Counter Mode)
Key Size: 256 bits (32 bytes)
Nonce Size: 96 bits (12 bytes) - Random per encryption
Tag Size: 128 bits (16 bytes) - Authentication
Key Source: Configuration (Azure Key Vault in production)
```

### **PBKDF2 Configuration**
```
Algorithm: PBKDF2-HMAC-SHA256
Iterations: 100,000 (OWASP recommended)
Salt Size: 128 bits (16 bytes) - Random per token
Output Size: 256 bits (32 bytes)
Verification: Constant-time comparison
```

### **Password Generation Standards**
```
Length: 16 characters minimum
Character Classes: 4 (Upper, Lower, Digits, Symbols)
Entropy: ~95 bits (16 chars from 90 char set)
Randomness: Cryptographically secure (RNG)
Pattern Avoidance: Post-generation shuffling
```

## Runtime Security Measures

### **HTTP Security Headers**
```http
Cache-Control: no-store, no-cache, must-revalidate, private
Pragma: no-cache
X-Content-Type-Options: nosniff
```

### **Request Validation Chain**
```mermaid
graph TD
    A[Incoming Request] --> B{Valid Email Format?}
    B -->|No| C[400 Bad Request]
    B -->|Yes| D{User Exists?}
    D -->|No| E[404 Not Found]
    D -->|Yes| F{Request Authorized?}
    F -->|No| G[403 Forbidden]
    F -->|Yes| H[Process Request]
    
    H --> I{Password Available?}
    I -->|No| J[400 Bad Request]
    I -->|Yes| K{Link Expired?}
    K -->|Yes| L[410 Gone]
    K -->|No| M{Already Retrieved?}
    M -->|Yes| N[410 Gone]
    M -->|No| O[Decrypt & Return]
```

## Audit & Compliance

### **Audit Trail Requirements**
- **Who**: User email, supervisor email, system, IP address
- **What**: Action type (created, approved, retrieved, expired)
- **When**: UTC timestamp with millisecond precision
- **Where**: IP address, container location, function name

### **Data Retention Policy**
```
Password Reset Requests: 90 days (configurable)
Audit Logs: 7 years (compliance requirement)
Encrypted Passwords: Deleted after retrieval
Approval Tokens: Deleted after expiration
```

### **Security Monitoring Points**
1. **Failed retrieval attempts** → Potential compromise
2. **Expired link access** → User education needed
3. **Multiple requests per user** → Potential abuse
4. **Cross-partition queries** → Performance impact
5. **Decryption failures** → Key rotation needed

## Threat Mitigation

### **OWASP Top 10 Coverage**
- **A01 Broken Access Control**: Multi-step approval, time limits
- **A02 Cryptographic Failures**: AES-256-GCM, PBKDF2, secure RNG
- **A03 Injection**: Parameterized queries, input validation
- **A04 Insecure Design**: Security-by-design architecture
- **A07 ID/Auth Failures**: Strong token hashing, rate limiting
- **A09 Security Logging**: Comprehensive audit trail

### **Zero Trust Principles**
- **Never Trust**: Every request validated independently
- **Always Verify**: Multi-layer authentication and authorization
- **Least Privilege**: Minimal required access only
- **Assume Breach**: Comprehensive logging and monitoring
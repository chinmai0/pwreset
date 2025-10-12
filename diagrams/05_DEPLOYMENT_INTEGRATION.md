# Deployment & Integration Architecture

## Azure Cloud Architecture

```mermaid
graph TB
    subgraph "Azure Resource Group"
        subgraph "Compute Layer"
            AF[Azure Functions App<br/>Consumption Plan]
            LA[Logic App<br/>Standard Workflow]
        end
        
        subgraph "Data Layer"
            CD[(Cosmos DB<br/>3 Containers)]
            KV[Azure Key Vault<br/>Encryption Keys]
        end
        
        subgraph "Communication Layer"
            ACS[Azure Communication Services<br/>Email Provider]
            AI[Application Insights<br/>Monitoring & Logging]
        end
        
        subgraph "External Integration"
            SN[ServiceNow Instance<br/>Approval Workflow]
        end
    end
    
    subgraph "Client Layer"
        WEB[Angular SPA<br/>Static Web App]
        USER[End Users<br/>Voice/Email Input]
    end
    
    USER --> WEB
    WEB --> AF
    AF --> CD
    AF --> KV
    AF --> ACS
    AF --> AI
    AF --> SN
    SN --> LA
    LA --> CD
```

## Integration Patterns

### **Synchronous Integration**
```mermaid
sequenceDiagram
    participant Client
    participant Functions
    participant CosmosDB
    participant KeyVault
    
    Client->>Functions: HTTP Request
    Functions->>KeyVault: Get encryption key
    KeyVault-->>Functions: Return key
    Functions->>CosmosDB: CRUD operations
    CosmosDB-->>Functions: Response
    Functions-->>Client: HTTP Response
```

### **Asynchronous Integration**
```mermaid
sequenceDiagram
    participant Functions
    participant ServiceNow
    participant LogicApp
    participant CosmosDB
    
    Functions->>ServiceNow: Create ticket
    ServiceNow-->>Functions: Ticket number
    
    Note over ServiceNow: Supervisor approval
    ServiceNow->>LogicApp: Webhook trigger
    LogicApp->>CosmosDB: Update status directly
```

## Environment Configuration

### **Development Environment**
```
Azure Functions: Local (func start)
Cosmos DB: Azure (shared dev instance)
ServiceNow: Development instance
Email: Mock/Console output
Key Vault: Local configuration
Monitoring: Local console + dev Application Insights
```

### **Production Environment**
```
Azure Functions: Consumption plan (auto-scale)
Cosmos DB: Production instance (geo-redundant)
ServiceNow: Production instance
Email: Azure Communication Services
Key Vault: Production vault (RBAC enabled)
Monitoring: Application Insights + Azure Monitor
```

## Security Integration

### **Key Management Architecture**
```mermaid
graph LR
    subgraph "Azure Key Vault"
        EK[Encryption Key<br/>AES-256]
        CS[Connection Strings<br/>Cosmos DB]
        SP[Service Principals<br/>Auth Tokens]
    end
    
    subgraph "Azure Functions"
        MSI[Managed Identity<br/>Key Vault Access]
        CONFIG[Configuration<br/>Key Vault References]
    end
    
    MSI --> EK
    MSI --> CS
    CONFIG --> EK
    CONFIG --> CS
```

### **Network Security**
```
- Azure Functions: HTTPS only, minimum TLS 1.2
- Cosmos DB: Private endpoints, firewall rules
- Key Vault: RBAC, access policies, audit logging
- ServiceNow: Mutual TLS, IP restrictions
- Logic App: Managed connectors, secure parameters
```

## Deployment Pipeline

```mermaid
graph TD
    A[Source Code<br/>Git Repository] --> B[CI Pipeline<br/>GitHub Actions]
    B --> C[Build & Test<br/>Unit Tests + Integration]
    C --> D[Security Scan<br/>SAST/DAST]
    D --> E{Quality Gates}
    E -->|Pass| F[Deploy to Staging]
    E -->|Fail| G[Block Deployment]
    F --> H[Smoke Tests<br/>End-to-End]
    H --> I{Approval Gate}
    I -->|Approved| J[Deploy to Production]
    I -->|Rejected| K[Rollback]
    J --> L[Monitor & Validate]
```

## Configuration Management

### **Environment-Specific Settings**
```json
{
  "Development": {
    "BYPASS_SUPERVISOR_APPROVAL": "true",
    "FUNCTION_APP_BASE_URL": "http://localhost:7071",
    "PASSWORD_TTL_MINUTES": "60"
  },
  "Production": {
    "BYPASS_SUPERVISOR_APPROVAL": "false",
    "FUNCTION_APP_BASE_URL": "https://pwreset-prod.azurewebsites.net",
    "PASSWORD_TTL_MINUTES": "10"
  }
}
```

### **Key Vault Integration**
```
Connection Strings: @Microsoft.KeyVault(VaultName=kv-pwreset;SecretName=cosmos-connection)
Encryption Key: @Microsoft.KeyVault(VaultName=kv-pwreset;SecretName=password-encryption-key)
ServiceNow Credentials: @Microsoft.KeyVault(VaultName=kv-pwreset;SecretName=servicenow-auth)
```

## Monitoring & Observability

### **Application Insights Integration**
```mermaid
graph TB
    subgraph "Telemetry Sources"
        AF[Azure Functions<br/>Custom Metrics]
        LA[Logic App<br/>Workflow Metrics]
        CD[Cosmos DB<br/>Database Metrics]
    end
    
    subgraph "Application Insights"
        AI[Telemetry Collection]
        DASH[Custom Dashboards]
        ALERT[Alert Rules]
    end
    
    subgraph "Monitoring Outputs"
        EMAIL[Email Alerts]
        TEAMS[Teams Notifications]
        PAGER[PagerDuty Integration]
    end
    
    AF --> AI
    LA --> AI
    CD --> AI
    AI --> DASH
    AI --> ALERT
    ALERT --> EMAIL
    ALERT --> TEAMS
    ALERT --> PAGER
```

### **Key Metrics Dashboard**
- **Request Volume**: Requests per minute/hour
- **Success Rate**: HTTP 2xx vs error rates
- **Response Time**: P95/P99 latency percentiles
- **Password Generation**: Rate and success metrics
- **ServiceNow Integration**: API call success rates
- **Security Events**: Failed retrievals, expired attempts

## Disaster Recovery

### **Backup Strategy**
```
Cosmos DB: Automatic backups (7-day retention)
Key Vault: Geo-replicated, automatic backup
Application Code: Git repository (distributed)
Configuration: Infrastructure as Code (ARM templates)
```

### **Recovery Procedures**
```
RTO (Recovery Time Objective): 4 hours
RPO (Recovery Point Objective): 1 hour
Failover: Cross-region deployment capability
Data Recovery: Point-in-time restore from backups
```

## Integration Testing Strategy

### **Test Environments**
```mermaid
graph LR
    DEV[Development<br/>Local + Mock] --> QA[QA Environment<br/>Shared Resources]
    QA --> STAGE[Staging<br/>Production-like]
    STAGE --> PROD[Production<br/>Live System]
```

### **Test Categories**
- **Unit Tests**: Individual component testing
- **Integration Tests**: API endpoint testing
- **Security Tests**: Encryption, authentication, authorization
- **Performance Tests**: Load testing, stress testing
- **End-to-End Tests**: Complete workflow validation

## Compliance & Governance

### **Data Residency**
- Primary Region: Based on organizational requirements
- Backup Region: Geo-paired region for disaster recovery
- Data Classification: Internal use, employee PII handling

### **Compliance Controls**
- **SOC 2 Type II**: Azure compliance inheritance
- **GDPR**: Data retention policies, right to erasure
- **SOX**: Audit trail requirements, change management
- **Industry Standards**: NIST Cybersecurity Framework alignment
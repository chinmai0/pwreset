# State Flow Diagrams

## Application State Flow

```mermaid
graph TD
    Start[User Lands on App] --> CheckState{Has Session<br/>State?}
    
    CheckState -->|Yes| ShowSession[Landing: Show Session Info]
    CheckState -->|No| ShowWelcome[Landing: Show Welcome]
    
    ShowSession --> ContinueOrFresh{User Choice}
    ContinueOrFresh -->|Continue| StatusPage[Navigate to Status]
    ContinueOrFresh -->|Start Fresh| ClearState[Clear State] --> RequestPage
    
    ShowWelcome --> RequestPage[Navigate to Request]
    
    RequestPage --> HasEmail{Email in<br/>State?}
    HasEmail -->|Yes| ShowChoices[Show Action Choices]
    HasEmail -->|No| CaptureEmail[Capture Email via Voice/Text]
    
    CaptureEmail --> ValidateEmail[Validate Email]
    ValidateEmail -->|Valid| SaveEmail[Save to AppStateService]
    ValidateEmail -->|Invalid| CaptureEmail
    
    SaveEmail --> ShowChoices
    
    ShowChoices --> UserAction{User Action}
    UserAction -->|New Request| CreateRequest[Create Password Reset]
    UserAction -->|Check Status| StatusPage
    
    CreateRequest --> SaveTicket[Save Ticket ID to State]
    SaveTicket --> StatusPage
    
    StatusPage --> LoadState[Load State from<br/>Navigation or Storage]
    LoadState --> DisplayStatus[Display Status]
    
    DisplayStatus --> RefreshAction{User Action}
    RefreshAction -->|Refresh| FetchStatus[Fetch Latest Status]
    RefreshAction -->|Dev Approve| BypassApproval[Approve Request]
    
    FetchStatus --> UpdateState[Update AppStateService]
    BypassApproval --> FetchStatus
    
    UpdateState --> DisplayStatus
```

## State Persistence Strategy

```mermaid
graph LR
    subgraph "Component Layer"
        Landing[Landing Component]
        Request[Request Component]
        Status[Status Component]
    end
    
    subgraph "State Management"
        AppState[AppStateService<br/>Signals]
        Session[sessionStorage]
        Router[Router Navigation State]
    end
    
    subgraph "Backend"
        API[REST API]
    end
    
    Landing -->|Read State| AppState
    Request -->|Read/Write State| AppState
    Status -->|Read/Write State| AppState
    
    AppState <-->|Persist/Load| Session
    
    Request -->|Pass Context| Router
    Status -->|Read Context| Router
    
    Request -->|HTTP Calls| API
    Status -->|HTTP Calls| API
    API -->|Response| Request
    API -->|Response| Status
    
    Request -->|Update on Success| AppState
    Status -->|Update on Success| AppState
```

## Request Creation Flow

```mermaid
sequenceDiagram
    participant U as User
    participant RC as Request Component
    participant AS as AppStateService
    participant API as Backend API
    participant SS as sessionStorage
    participant SC as Status Component
    
    U->>RC: Enter Email
    RC->>API: POST /api/users/{email}
    API-->>RC: User Valid ✓
    RC->>AS: setUserEmail(email)
    AS->>SS: Save State
    
    U->>RC: Click "Create Request"
    RC->>API: POST /api/reset/request
    API-->>RC: {ticketId, status}
    RC->>AS: updateState({ticketId, status})
    AS->>SS: Save State
    
    RC->>SC: Navigate with State
    SC->>AS: Read State
    SC->>API: GET /api/reset/{id}/status
    API-->>SC: {status, details}
    SC->>AS: updateState({status})
    AS->>SS: Save State
    SC->>U: Display Status
```

## Status Check Flow

```mermaid
sequenceDiagram
    participant U as User
    participant LC as Landing Component
    participant AS as AppStateService
    participant SS as sessionStorage
    participant SC as Status Component
    participant API as Backend API
    
    U->>LC: Lands on Page
    LC->>AS: Read State
    AS->>SS: Load from Storage
    SS-->>AS: {userEmail, ticketId, status}
    AS-->>LC: State Data
    
    LC->>U: Show "Session Found"
    U->>LC: Click "Continue to Status"
    
    LC->>SC: Navigate (no state needed)
    SC->>AS: Read ticketId from State
    AS-->>SC: ticketId
    
    SC->>API: GET /api/reset/{ticketId}/status
    API-->>SC: {status, details}
    
    SC->>AS: updateState({status})
    AS->>SS: Save Updated State
    SC->>U: Display Current Status
```

## Page Refresh Handling

```mermaid
graph TD
    Refresh[Page Refreshed] --> LoadStorage[AppStateService.loadFromStorage]
    
    LoadStorage --> ParseJSON{Parse<br/>JSON}
    ParseJSON -->|Parse Error| DefaultState[Return Default State]
    ParseJSON -->|Success| ValidateState{isValidState?}
    
    ValidateState -->|Invalid| WarnLog[Console Warn] --> DefaultState
    ValidateState -->|Valid| RestoreState[Restore State]
    
    DefaultState --> InitComponent[Component ngOnInit]
    RestoreState --> InitComponent
    
    InitComponent --> CheckState{Has State?}
    CheckState -->|Yes| PrePopulate[Pre-populate UI<br/>with State]
    CheckState -->|No| FreshStart[Show Fresh UI]
    
    PrePopulate --> UserContinues[User Continues<br/>from Previous State]
    FreshStart --> UserStarts[User Starts<br/>New Flow]
```

## Error Handling Flow

```mermaid
graph TD
    APICall[HTTP Request] --> Response{Response<br/>Status}
    
    Response -->|200-299| Success[Success Handler]
    Response -->|400| BadRequest[Invalid Request<br/>Toast Error]
    Response -->|404| NotFound[Not Found<br/>Toast Error]
    Response -->|409| Conflict[Duplicate Request<br/>Toast Warning]
    Response -->|410| Gone[Already Used<br/>Toast Error]
    Response -->|500-599| ServerError[Server Error<br/>Toast Error]
    
    Success --> UpdateState[Update AppStateService]
    BadRequest --> LogError[Console Log]
    NotFound --> LogError
    Conflict --> LogError
    Gone --> LogError
    ServerError --> LogError
    
    LogError --> ShowMessage[Show User Message]
    UpdateState --> Navigate[Navigate or Update UI]
```

## State Validation Process

```mermaid
graph TD
    Load[Load from sessionStorage] --> Parse{JSON<br/>Parse}
    
    Parse -->|Error| Invalid[Invalid State]
    Parse -->|Success| CheckNull{Is null?}
    
    CheckNull -->|Yes| Invalid
    CheckNull -->|No| CheckObject{Is object?}
    
    CheckObject -->|No| Invalid
    CheckObject -->|Yes| CheckEmail{userEmail:<br/>string | null?}
    
    CheckEmail -->|No| Invalid
    CheckEmail -->|Yes| CheckTicket{ticketId:<br/>string | null?}
    
    CheckTicket -->|No| Invalid
    CheckTicket -->|Yes| CheckStatus{requestStatus:<br/>string | null?}
    
    CheckStatus -->|No| Invalid
    CheckStatus -->|Yes| Valid[Valid State ✓]
    
    Invalid --> Default[Use Default State]
    Valid --> Return[Return Loaded State]
```

## Component Communication

```mermaid
graph TD
    subgraph "Shared State (AppStateService)"
        Email[userEmail: string | null]
        Ticket[ticketId: string | null]
        Status[requestStatus: string | null]
    end
    
    subgraph "Landing Component"
        L1[Read: userEmail, ticketId]
        L2[Write: None]
        L3[Action: Clear State]
    end
    
    subgraph "Request Component"
        R1[Read: userEmail]
        R2[Write: userEmail, ticketId, status]
        R3[Action: Create/Reset]
    end
    
    subgraph "Status Component"
        S1[Read: userEmail, ticketId, status]
        S2[Write: status]
        S3[Action: Refresh/Approve]
    end
    
    Email --> L1
    Ticket --> L1
    Email --> R1
    
    R2 --> Email
    R2 --> Ticket
    R2 --> Status
    
    Email --> S1
    Ticket --> S1
    Status --> S1
    
    S2 --> Status
```

## Session Lifecycle

```mermaid
stateDiagram-v2
    [*] --> NoSession: App Start
    
    NoSession --> EmailEntered: User Enters Email
    EmailEntered --> EmailValidated: Validation Success
    EmailValidated --> RequestCreated: Create Request
    EmailValidated --> StatusChecked: Check Status
    
    RequestCreated --> PendingApproval: Request Pending
    RequestCreated --> Approved: Auto-Approved
    
    PendingApproval --> Approved: Supervisor Approves
    PendingApproval --> Expired: Request Expires
    
    StatusChecked --> PendingApproval: Has Pending Request
    StatusChecked --> Approved: Already Approved
    StatusChecked --> NoRequest: No Request Found
    
    Approved --> PasswordRetrieved: User Retrieves Password
    PasswordRetrieved --> [*]: Complete
    
    Expired --> [*]: Start Over
    NoRequest --> EmailValidated: Back to Actions
    
    EmailValidated --> NoSession: Start Fresh
    PendingApproval --> NoSession: Start Fresh
    StatusChecked --> NoSession: Start Fresh
```

## Key Patterns

### 1. State Priority Pattern
```
Navigation State (immediate) → AppStateService (persistent) → Default State
```

### 2. Update Pattern
```
API Response → Update AppStateService → Auto-save to sessionStorage → UI Updates (via Signals)
```

### 3. Error Pattern
```
HTTP Error → Parse Status Code → Show Specific Message → Log to Console → Keep State Intact
```

### 4. Navigation Pattern
```
User Action → Update State → Navigate with Context → Read Context or Fallback to State
```

### 5. Validation Pattern
```
Load from Storage → Validate Structure → Use if Valid → Default if Invalid → Console Warn
```

---

## Best Practices Implemented

1. **Single Source of Truth**: AppStateService is the authoritative state
2. **Fail-Safe**: Always provide defaults when state is missing/invalid
3. **User-Friendly**: Clear error messages and visual feedback
4. **Performance**: Use signals for reactive updates
5. **Debugging**: Console logs for all error scenarios
6. **Persistence**: Auto-save to sessionStorage on every update
7. **Security**: Use sessionStorage (cleared on tab close) not localStorage
8. **Type Safety**: TypeScript guards for state validation


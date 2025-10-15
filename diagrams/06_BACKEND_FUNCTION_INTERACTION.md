# Backend Function Interaction Diagram

## Core Service Dependencies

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

    class User {
        +string Id
        +string Email
        +string EmployeeId
        +string SupervisorEmail
        +string SecondaryEmail
        +string Department
        +string FirstName
        +string LastName
    }

    ResetRequest --> IUsersStore
    ResetRequest --> IResetsStore
    ResetRequest --> IPasswordGenerator
    ResetRequest --> IPasswordEncryptor
    ResetRequest --> ITokenHasher
    IResetsStore --> PasswordResetRequest
    IUsersStore --> User
```

## Security Layer Dependencies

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

## Data Layer Dependencies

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

## Complete Backend Architecture

```mermaid
graph TB
    subgraph "HTTP Functions Layer"
        RF[ResetRequest Function]
        PR[ResetPasswordRetrieve Function]
        SC[ServiceNowApprovalCallback Function]
        UG[UsersGet Function]
        ST[SpeechTokenGet Function]
        DA[DevApprovalBypass Function]
    end
    
    subgraph "Business Logic / Security Layer"
        PG[IPasswordGenerator<br/>SecurePasswordGenerator]
        PE[IPasswordEncryptor<br/>AesPasswordEncryptor]
        TH[ITokenHasher<br/>Pbkdf2TokenHasher]
    end
    
    subgraph "Data Access Layer"
        US[IUsersStore<br/>UsersStore]
        RS[IResetsStore<br/>ResetsStore]
        CF[ICosmosFactory<br/>CosmosFactory]
    end
    
    subgraph "External Integrations"
        AN[IApprovalNotifier<br/>ServiceNowApprovalNotifier]
        ES[IEmailService<br/>AzureCommunicationEmailService]
    end
    
    subgraph "Data Storage"
        UC[(Users Container)]
        PC[(PendingRequests Container)]
        MC[(PasswordResetRequests1 Container)]
    end
    
    RF --> US
    RF --> RS
    RF --> PG
    RF --> PE
    RF --> TH
    RF --> AN
    RF --> ES
    
    PR --> RS
    PR --> PE
    
    SC --> RS
    
    UG --> US
    
    DA --> RS
    
    US --> CF
    RS --> CF
    
    CF --> UC
    CF --> PC
    CF --> MC
    
    AN -.->|HTTP| SN[ServiceNow API]
    ES -.->|HTTP| ACS[Azure Communication Services]
```

## Function Call Flow Example

```mermaid
sequenceDiagram
    participant RF as ResetRequest Function
    participant US as IUsersStore
    participant RS as IResetsStore
    participant TH as ITokenHasher
    participant PG as IPasswordGenerator
    participant PE as IPasswordEncryptor
    participant AN as IApprovalNotifier
    participant ES as IEmailService
    
    Note over RF: First Request (Create)
    RF->>US: GetByEmailAsync(email)
    US-->>RF: User object
    RF->>TH: Hash(token)
    TH-->>RF: tokenHash
    RF->>RS: CreatePendingAsync(request)
    RS-->>RF: created request
    RF->>AN: NotifySupervisorAsync(...)
    AN-->>RF: (success, ticketNumber)
    RF->>RS: MoveToMainContainerAsync(request)
    RS-->>RF: moved request
    
    Note over RF: Second Request (Generate Password)
    RF->>RS: GetLatestForUserInMainAsync(email)
    RS-->>RF: approved request
    RF->>PG: GeneratePassword(16)
    PG-->>RF: plainPassword
    RF->>PE: Encrypt(plainPassword)
    PE-->>RF: encryptedPassword
    RF->>RS: ReplaceAsync(request)
    RS-->>RF: updated request
    RF->>ES: SendPasswordRetrievalLinkAsync(...)
    ES-->>RF: email sent
```

## Dependency Injection Configuration

From `Program.cs`:

```
builder.Services
    // Data Layer
    .AddSingleton<ICosmosFactory, CosmosFactory>()
    .AddSingleton<IUsersStore, UsersStore>()
    .AddSingleton<IResetsStore, ResetsStore>()
    
    // Security Layer
    .AddSingleton<ITokenHasher, Pbkdf2TokenHasher>()
    .AddSingleton<IPasswordGenerator, SecurePasswordGenerator>()
    .AddSingleton<IPasswordEncryptor, AesPasswordEncryptor>()
    
    // Integration Layer
    .AddHttpClient()
    .AddSingleton<IApprovalNotifier, ServiceNowApprovalNotifier>()
    .AddSingleton<IEmailService, AzureCommunicationEmailService>();
```

## Key Design Patterns

- **Dependency Injection**: All services injected via constructor
- **Interface Segregation**: Each service has a focused interface
- **Repository Pattern**: Data access abstracted through stores
- **Strategy Pattern**: Multiple implementations (ACS/SendGrid for email)
- **Factory Pattern**: CosmosFactory manages container instances
- **Singleton Lifetime**: All services registered as singletons for performance


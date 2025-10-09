# Two-Container Architecture for Password Reset Requests

## Overview

The password reset system uses a **two-container architecture** to handle the scenario where the ServiceNow ticket number is not immediately available when a request is created.

## Container Structure

### 1. PendingRequests Container
- **Partition Key**: `/UserEmail`
- **Purpose**: Temporary storage for password reset requests before ServiceNow ticket number is assigned
- **Lifecycle**: Short-lived, documents are moved to main container once ticket number is obtained

### 2. PasswordResetRequests1 Container
- **Partition Key**: `/ServiceNowTicketNumber`
- **Purpose**: Final storage for password reset requests with ServiceNow ticket numbers
- **Lifecycle**: Long-term storage for approved and completed requests

## Why Two Containers?

Cosmos DB partition keys are **immutable** - once a document is created, you cannot change its partition key. Since the ServiceNow ticket number is:
1. Not known at request creation time
2. Received asynchronously from ServiceNow API
3. Required as the partition key for efficient queries in the main container

We need an intermediary container to store requests until the ticket number is available.

## Data Flow

```
┌─────────────────────────────────────────────────────────────┐
│  Step 1: User Creates Password Reset Request                │
└─────────────────────────────────────────────────────────────┘
                          │
                          ▼
┌─────────────────────────────────────────────────────────────┐
│  Document Created in PendingRequests Container              │
│  Partition Key: UserEmail                                   │
│  ServiceNowTicketNumber: null                               │
└─────────────────────────────────────────────────────────────┘
                          │
                          ▼
┌─────────────────────────────────────────────────────────────┐
│  ServiceNow Ticket Created via API                          │
│  Response: { "result": { "number": "INC0010" } }           │
└─────────────────────────────────────────────────────────────┘
                          │
                          ▼
┌─────────────────────────────────────────────────────────────┐
│  Document Moved to PasswordResetRequests1 Container        │
│  Partition Key: ServiceNowTicketNumber (INC0010)           │
│  Original document deleted from PendingRequests            │
└─────────────────────────────────────────────────────────────┘
```

## Configuration

### Environment Variables

```json
{
  "COSMOS_USERS_CONTAINER": "Users",
  "COSMOS_RESETS_PENDING_CONTAINER": "PendingRequests",
  "COSMOS_RESETS_CONTAINER": "PasswordResetRequests1"
}
```

### Container Setup

#### PendingRequests Container
```
Database: PasswordResetDB
Container: PendingRequests
Partition Key: /UserEmail
Throughput: 400 RU/s (or autoscale)
```

#### PasswordResetRequests1 Container
```
Database: PasswordResetDB
Container: PasswordResetRequests1
Partition Key: /ServiceNowTicketNumber
Throughput: 400 RU/s (or autoscale)
TTL: Enabled (optional, for auto-expiry)
```

## API Methods

### IResetsStore Interface

#### Pending Container Operations
```csharp
// Create document in pending container
Task<PasswordResetRequest> CreatePendingAsync(PasswordResetRequest doc, CancellationToken ct = default);

// Get document from pending container (requires partition key: UserEmail)
Task<PasswordResetRequest?> GetPendingByIdAsync(string id, string userEmail, CancellationToken ct = default);

// Update document in pending container
Task<PasswordResetRequest> ReplacePendingAsync(PasswordResetRequest doc, CancellationToken ct = default);

// Get latest pending request for a user
Task<PasswordResetRequest?> GetLatestPendingForUserAsync(string userEmail, CancellationToken ct = default);

// Delete from pending container
Task DeletePendingAsync(string id, string userEmail, CancellationToken ct = default);
```

#### Main Container Operations
```csharp
// Create document in main container (requires ServiceNowTicketNumber)
Task<PasswordResetRequest> CreateAsync(PasswordResetRequest doc, CancellationToken ct = default);

// Get document from main container (requires partition key: ServiceNowTicketNumber)
Task<PasswordResetRequest?> GetByIdAsync(string id, string ticketNumber, CancellationToken ct = default);

// Get document by ID using cross-partition query (slower, but works without partition key)
Task<PasswordResetRequest?> GetByIdAsync(string id, CancellationToken ct = default);

// Update document in main container
Task<PasswordResetRequest> ReplaceAsync(PasswordResetRequest doc, CancellationToken ct = default);

// Get by ticket number
Task<PasswordResetRequest?> GetByTicketNumberAsync(string ticketNumber, CancellationToken ct = default);
```

#### Migration Operation
```csharp
// Move document from pending to main container
Task<PasswordResetRequest> MoveToMainContainerAsync(PasswordResetRequest doc, CancellationToken ct = default);
```

## Code Example

### Creating a Request

```csharp
// Step 1: Create in pending container
var request = new PasswordResetRequest
{
    Id = Guid.NewGuid().ToString(),
    UserEmail = "user@example.com",
    EmployeeId = "EMP123",
    Status = ResetStatus.PendingApproval,
    ServiceNowTicketNumber = null  // Not assigned yet
};

await _resets.CreatePendingAsync(request, ct);

// Step 2: Create ServiceNow ticket
var (success, ticketNumber) = await _notifier.NotifySupervisorAsync(...);

// Step 3: If ticket number received, move to main container
if (success && !string.IsNullOrWhiteSpace(ticketNumber))
{
    request.ServiceNowTicketNumber = ticketNumber;
    await _resets.MoveToMainContainerAsync(request, ct);
}
```

### Retrieving a Request

```csharp
// If you know the ticket number (efficient)
var request = await _resets.GetByIdAsync(requestId, ticketNumber, ct);

// If you don't know the ticket number (cross-partition query, slower)
var request = await _resets.GetByIdAsync(requestId, ct);

// For pending requests
var pending = await _resets.GetPendingByIdAsync(requestId, userEmail, ct);
```

## Important Considerations

### 1. Fallback Scenario
If ServiceNow API fails to return a ticket number, the document remains in `PendingRequests` container. This means:
- Queries by ticket number won't find it
- Cross-partition queries are needed to locate the document
- Consider implementing a retry mechanism or fallback ticket number generation

### 2. Migration Atomicity
The `MoveToMainContainerAsync` method:
1. Creates document in main container
2. Deletes from pending container

If step 2 fails, the document exists in both containers. This is acceptable as:
- The main container is the source of truth
- Duplicate in pending will eventually expire or be cleaned up

### 3. Query Performance
- **Pending Container**: Efficient queries by UserEmail (partition key)
- **Main Container**: Efficient queries by ServiceNowTicketNumber (partition key)
- **Cross-Partition Queries**: Use sparingly, more expensive in terms of RU/s

### 4. Approval Flow
When ServiceNow sends an approval callback:
- The document should already be in the main container
- The callback includes the request ID
- Use cross-partition query to find the document if ticket number is not provided

## Cosmos DB Setup Script

```bash
# Create PendingRequests container
az cosmosdb sql container create \
  --account-name passwordreset-cosmos \
  --database-name PasswordResetDB \
  --name PendingRequests \
  --partition-key-path "/UserEmail" \
  --throughput 400

# Create PasswordResetRequests1 container
az cosmosdb sql container create \
  --account-name passwordreset-cosmos \
  --database-name PasswordResetDB \
  --name PasswordResetRequests1 \
  --partition-key-path "/ServiceNowTicketNumber" \
  --throughput 400 \
  --ttl 2592000  # Optional: 30 days TTL
```

## Monitoring and Cleanup

### Metrics to Monitor
1. **Pending Container Size**: Should remain small, as documents move to main quickly
2. **Migration Success Rate**: Track how many documents successfully move to main
3. **Orphaned Documents**: Documents in pending without ticket numbers

### Cleanup Strategy
1. Enable TTL on `PendingRequests` container (e.g., 7 days)
2. Implement scheduled job to find and handle orphaned requests
3. Log when documents remain in pending beyond expected duration

## Troubleshooting

### Document Not Found
1. Check pending container: `GetPendingByIdAsync(id, userEmail)`
2. Check main container: `GetByIdAsync(id)` (cross-partition)
3. Verify ServiceNow ticket was created successfully

### Duplicate Documents
- If document exists in both containers, the main container version is authoritative
- Clean up pending container duplicate manually or via TTL

### Performance Issues
- Avoid excessive cross-partition queries
- Use partition key when known (UserEmail for pending, TicketNumber for main)
- Monitor RU/s consumption and adjust throughput if needed

## Migration from Single Container

If migrating from old single-container setup:
1. Create `PendingRequests` container
2. Update code to use new data access patterns
3. Existing documents in old container can be migrated manually or left as-is
4. New requests will use two-container pattern


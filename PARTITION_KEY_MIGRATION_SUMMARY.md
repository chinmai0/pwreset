# Partition Key Migration Summary

## Changes Made

### Overview
Updated the password reset system to use `/ServiceNowTicketNumber` as the partition key for the main container, with an intermediary `PendingRequests` container for requests before the ticket number is assigned.

---

## 🎯 Container Architecture

### Before
- Single container: `PasswordResetRequests`
- Partition key: `/UserEmail`

### After
- **Two containers**:
  1. **PendingRequests** (Partition key: `/UserEmail`)
     - Temporary storage before ServiceNow ticket number is assigned
     - Short-lived documents
  
  2. **PasswordResetRequests1** (Partition key: `/ServiceNowTicketNumber`)
     - Final storage after ticket number is assigned
     - Long-term storage for approved/completed requests

---

## 📁 Files Modified

### Configuration Files
1. **local.settings.json**
   - Added: `COSMOS_RESETS_PENDING_CONTAINER: "PendingRequests"`
   - Kept: `COSMOS_RESETS_CONTAINER: "PasswordResetRequests1"`

### Data Layer
2. **Data/ICosmosFactory.cs**
   - Added: `Container PendingResets { get; }`
   - Updated comments for partition keys

3. **Data/CosmosFactory.cs**
   - Added `PendingResets` container initialization
   - Reads `COSMOS_RESETS_PENDING_CONTAINER` from config

4. **Data/IResetsStore.cs**
   - Added pending container operations:
     - `CreatePendingAsync()`
     - `GetPendingByIdAsync()`
     - `ReplacePendingAsync()`
     - `GetLatestPendingForUserAsync()`
     - `DeletePendingAsync()`
   - Updated main container operations to use `ServiceNowTicketNumber` partition key
   - Added: `MoveToMainContainerAsync()` for migration between containers

5. **Data/ResetStore.cs**
   - Complete rewrite to support two containers
   - Pending operations use `/UserEmail` partition key
   - Main operations use `/ServiceNowTicketNumber` partition key
   - Implemented migration logic

### Business Logic
6. **Functions/ResetRequest.cs**
   - Changed `CreateAsync()` → `CreatePendingAsync()` for initial request creation
   - Changed `GetLatestForUserAsync()` → `GetLatestPendingForUserAsync()`
   - Changed `ReplaceAsync()` → `ReplacePendingAsync()` for pending updates
   - Added logic to move document to main container when ticket number is received
   - Uses `MoveToMainContainerAsync()` after ServiceNow ticket creation

7. **Functions/ServiceNowApprovalCallback.cs**
   - Updated to use cross-partition query for main container
   - Added comments explaining pending vs main container logic

### Model Updates
8. **Models/PasswordResetRequest.cs**
   - Updated comments to document dual partition key strategy

### Documentation
9. **README.md** - Updated configuration examples
10. **pwreset-spec.md** - Updated container definitions and environment variables
11. **TWO_STEP_FLOW_GUIDE.md** - Updated configuration
12. **FIELD_MAPPING_SUMMARY.md** - Added container architecture note
13. **TWO_CONTAINER_ARCHITECTURE.md** - **NEW**: Comprehensive architecture documentation

---

## 🔄 Data Flow

```
User Request → PendingRequests Container (PK: UserEmail)
                        ↓
            ServiceNow API Called
                        ↓
            Ticket Number Received (e.g., INC0010)
                        ↓
PasswordResetRequests1 Container (PK: ServiceNowTicketNumber)
```

---

## ⚙️ Required Setup

### 1. Create Cosmos DB Containers

#### PendingRequests Container
```bash
az cosmosdb sql container create \
  --account-name passwordreset-cosmos \
  --database-name PasswordResetDB \
  --name PendingRequests \
  --partition-key-path "/UserEmail" \
  --throughput 400
```

#### PasswordResetRequests1 Container
```bash
az cosmosdb sql container create \
  --account-name passwordreset-cosmos \
  --database-name PasswordResetDB \
  --name PasswordResetRequests1 \
  --partition-key-path "/ServiceNowTicketNumber" \
  --throughput 400
```

### 2. Update Configuration

Ensure `local.settings.json` contains:
```json
{
  "Values": {
    "COSMOS_RESETS_PENDING_CONTAINER": "PendingRequests",
    "COSMOS_RESETS_CONTAINER": "PasswordResetRequests1"
  }
}
```

---

## 🔍 Key API Changes

### Creating a Request
**Before:**
```csharp
await _resets.CreateAsync(doc, ct);
await _resets.ReplaceAsync(doc, ct);
```

**After:**
```csharp
// Step 1: Create in pending container
await _resets.CreatePendingAsync(doc, ct);

// Step 2: Get ServiceNow ticket number
var (success, ticketNumber) = await _notifier.NotifySupervisorAsync(...);

// Step 3: Move to main container if ticket received
if (success && !string.IsNullOrWhiteSpace(ticketNumber))
{
    doc.ServiceNowTicketNumber = ticketNumber;
    await _resets.MoveToMainContainerAsync(doc, ct);
}
```

### Querying Requests
**Before:**
```csharp
// Partition key was UserEmail
var request = await _resets.GetByIdAsync(id, userEmail, ct);
```

**After:**
```csharp
// For pending requests
var pending = await _resets.GetPendingByIdAsync(id, userEmail, ct);

// For main container (with ticket number)
var request = await _resets.GetByIdAsync(id, ticketNumber, ct);

// Cross-partition query (when partition key unknown)
var request = await _resets.GetByIdAsync(id, ct);
```

---

## ✅ Build Status

```
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

All changes compile successfully with no errors.

---

## 📋 Migration Checklist

- [x] Updated data models and comments
- [x] Created two-container architecture
- [x] Updated CosmosFactory to support both containers
- [x] Implemented pending container operations
- [x] Implemented main container operations
- [x] Implemented migration logic between containers
- [x] Updated business logic to use new data access patterns
- [x] Updated all configuration files
- [x] Updated all documentation
- [x] Build verified successfully

### Still Required (Manual Steps)

- [ ] Create `PendingRequests` container in Azure Cosmos DB
- [ ] Create `PasswordResetRequests1` container in Azure Cosmos DB (if not exists)
- [ ] Verify partition key: `/ServiceNowTicketNumber` for PasswordResetRequests1
- [ ] Update Azure App Settings with `COSMOS_RESETS_PENDING_CONTAINER`
- [ ] Test the migration flow end-to-end

---

## 🚨 Important Notes

### 1. Partition Key Immutability
Cosmos DB partition keys cannot be changed after creation. This is why we need two containers:
- Documents start in `PendingRequests` with `/UserEmail` partition key
- Once ticket number is known, documents move to `PasswordResetRequests1` with `/ServiceNowTicketNumber` partition key

### 2. Fallback Handling
If ServiceNow doesn't return a ticket number:
- Document remains in `PendingRequests` container
- Consider implementing retry logic or fallback ticket generation
- Enable TTL on `PendingRequests` to clean up orphaned documents

### 3. Query Performance
- **With partition key**: ~1 RU
- **Cross-partition query**: 10-100+ RU (depending on container size)
- Use partition key whenever possible for optimal performance

### 4. ServiceNow Integration
The `ServiceNowTicketNumber` field is:
- Populated from ServiceNow API response (`result.number` or `result.sys_id`)
- Required for moving documents to main container
- Used as partition key for efficient queries by ticket number

---

## 📚 Additional Documentation

- **TWO_CONTAINER_ARCHITECTURE.md**: Detailed architecture explanation
- **FIELD_MAPPING_SUMMARY.md**: Field mappings including container info
- **pwreset-spec.md**: Updated technical specifications

---

## 🎉 Summary

Successfully migrated password reset system to use ServiceNow ticket number as partition key with intermediary container pattern. All code compiles successfully and is ready for testing after container creation in Azure Cosmos DB.


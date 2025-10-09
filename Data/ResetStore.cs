using Microsoft.Azure.Cosmos;
using VoiceReset.Functions.Models;

namespace VoiceReset.Functions.Data;

public sealed class ResetsStore : IResetsStore
{
    private readonly Container _pendingResets;
    private readonly Container _resets;

    public ResetsStore(ICosmosFactory cosmos)
    {
        _pendingResets = cosmos.PendingResets;
        _resets = cosmos.Resets;
    }

    // ========== PENDING CONTAINER OPERATIONS (Partition Key: UserEmail) ==========
    
    public async Task<PasswordResetRequest> CreatePendingAsync(PasswordResetRequest doc, CancellationToken ct = default)
    {
        var resp = await _pendingResets.CreateItemAsync(doc, new PartitionKey(doc.UserEmail), cancellationToken: ct);
        return resp.Resource;
    }

    public async Task<PasswordResetRequest?> GetPendingByIdAsync(string id, string userEmail, CancellationToken ct = default)
    {
        try
        {
            var resp = await _pendingResets.ReadItemAsync<PasswordResetRequest>(id, new PartitionKey(userEmail), cancellationToken: ct);
            return resp.Resource;
        }
        catch (CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<PasswordResetRequest> ReplacePendingAsync(PasswordResetRequest doc, CancellationToken ct = default)
    {
        var resp = await _pendingResets.ReplaceItemAsync(doc, doc.Id, new PartitionKey(doc.UserEmail), cancellationToken: ct);
        return resp.Resource;
    }

    public async Task<PasswordResetRequest?> GetLatestPendingForUserAsync(string userEmail, CancellationToken ct = default)
    {
        var q = new QueryDefinition("SELECT TOP 1 * FROM c WHERE c.UserEmail = @email ORDER BY c.RequestedAtUtc DESC")
            .WithParameter("@email", userEmail);
        using var it = _pendingResets.GetItemQueryIterator<PasswordResetRequest>(
            q,
            requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(userEmail), MaxItemCount = 1 });

        if (it.HasMoreResults)
        {
            var page = await it.ReadNextAsync(ct);
            return page.Resource.FirstOrDefault();
        }
        return null;
    }

    public async Task DeletePendingAsync(string id, string userEmail, CancellationToken ct = default)
    {
        await _pendingResets.DeleteItemAsync<PasswordResetRequest>(id, new PartitionKey(userEmail), cancellationToken: ct);
    }

    // ========== MAIN CONTAINER OPERATIONS (Partition Key: ServiceNowTicketNumber) ==========

    public async Task<PasswordResetRequest> CreateAsync(PasswordResetRequest doc, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(doc.ServiceNowTicketNumber))
            throw new InvalidOperationException("ServiceNowTicketNumber is required for main container");
            
        var resp = await _resets.CreateItemAsync(doc, new PartitionKey(doc.ServiceNowTicketNumber), cancellationToken: ct);
        return resp.Resource;
    }

    public async Task<PasswordResetRequest?> GetByIdAsync(string id, string ticketNumber, CancellationToken ct = default)
    {
        try
        {
            var resp = await _resets.ReadItemAsync<PasswordResetRequest>(id, new PartitionKey(ticketNumber), cancellationToken: ct);
            return resp.Resource;
        }
        catch (CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<PasswordResetRequest?> GetByIdAsync(string id, CancellationToken ct = default)
    {
        // Cross-partition query (slower, but works when partition key is unknown)
        var q = new QueryDefinition("SELECT * FROM c WHERE c.id = @id").WithParameter("@id", id);
        using var it = _resets.GetItemQueryIterator<PasswordResetRequest>(
            q,
            requestOptions: new QueryRequestOptions { MaxItemCount = 1 });

        if (it.HasMoreResults)
        {
            var page = await it.ReadNextAsync(ct);
            return page.Resource.FirstOrDefault();
        }
        return null;
    }

    public async Task<PasswordResetRequest?> GetByTicketNumberAsync(string ticketNumber, CancellationToken ct = default)
    {
        var q = new QueryDefinition("SELECT TOP 1 * FROM c WHERE c.ServiceNowTicketNumber = @ticket")
            .WithParameter("@ticket", ticketNumber);
        using var it = _resets.GetItemQueryIterator<PasswordResetRequest>(
            q,
            requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(ticketNumber), MaxItemCount = 1 });

        if (it.HasMoreResults)
        {
            var page = await it.ReadNextAsync(ct);
            return page.Resource.FirstOrDefault();
        }
        return null;
    }

    public async Task<PasswordResetRequest?> GetLatestForUserInMainAsync(string userEmail, CancellationToken ct = default)
    {
        // Cross-partition query: look for latest document for a given UserEmail
        // Note: This is more expensive than partitioned queries; use sparingly.
        var q = new QueryDefinition(
            "SELECT TOP 1 * FROM c WHERE c.UserEmail = @email ORDER BY c.RequestedAtUtc DESC")
            .WithParameter("@email", userEmail);

        using var it = _resets.GetItemQueryIterator<PasswordResetRequest>(q, requestOptions: new QueryRequestOptions { MaxItemCount = 1 });
        if (it.HasMoreResults)
        {
            var page = await it.ReadNextAsync(ct);
            return page.Resource.FirstOrDefault();
        }
        return null;
    }

    public async Task<PasswordResetRequest> ReplaceAsync(PasswordResetRequest doc, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(doc.ServiceNowTicketNumber))
            throw new InvalidOperationException("ServiceNowTicketNumber is required for main container");
            
        var resp = await _resets.ReplaceItemAsync(doc, doc.Id, new PartitionKey(doc.ServiceNowTicketNumber), cancellationToken: ct);
        return resp.Resource;
    }

    // ========== MIGRATION ==========

    public async Task<PasswordResetRequest> MoveToMainContainerAsync(PasswordResetRequest doc, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(doc.ServiceNowTicketNumber))
            throw new InvalidOperationException("ServiceNowTicketNumber is required to move to main container");

        // 1. Create in main container
        var created = await CreateAsync(doc, ct);

        // 2. Delete from pending container
        try
        {
            await DeletePendingAsync(doc.Id, doc.UserEmail, ct);
        }
        catch (CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            // Already deleted or never existed in pending - not a problem
        }

        return created;
    }
}

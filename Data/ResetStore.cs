using Microsoft.Azure.Cosmos;
using VoiceReset.Functions.Models;

namespace VoiceReset.Functions.Data;

public sealed class ResetsStore : IResetsStore
{
    private readonly Container _resets;

    public ResetsStore(ICosmosFactory cosmos) => _resets = cosmos.Resets;

    public async Task<PasswordResetRequest> CreateAsync(PasswordResetRequest doc, CancellationToken ct = default)
    {
        // Partition key is /UserEmail
        var resp = await _resets.CreateItemAsync(doc, new PartitionKey(doc.UserEmail), cancellationToken: ct);
        return resp.Resource;
    }

    public async Task<PasswordResetRequest?> GetByIdAsync(string id, string userEmail, CancellationToken ct = default)
    {
        try
        {
            var resp = await _resets.ReadItemAsync<PasswordResetRequest>(id, new PartitionKey(userEmail), cancellationToken: ct);
            return resp.Resource;
        }
        catch (CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }
    public async Task<PasswordResetRequest?> GetByIdAsync(string id, CancellationToken ct = default)
    {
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
    public async Task<PasswordResetRequest?> GetLatestForUserAsync(string userEmail, CancellationToken ct = default)
    {
        // Latest by RequestedAtUtc for a given user partition
        var q = new QueryDefinition("SELECT TOP 1 * FROM c WHERE c.UserEmail = @email ORDER BY c.RequestedAtUtc DESC")
            .WithParameter("@email", userEmail);
        using var it = _resets.GetItemQueryIterator<PasswordResetRequest>(
            q,
            requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(userEmail), MaxItemCount = 1 });

        if (it.HasMoreResults)
        {
            var page = await it.ReadNextAsync(ct);
            return page.Resource.FirstOrDefault();
        }
        return null;
    }
    public async Task<PasswordResetRequest> ReplaceAsync(PasswordResetRequest doc, CancellationToken ct = default)
    {
        var resp = await _resets.ReplaceItemAsync(doc, doc.Id, new PartitionKey(doc.UserEmail), cancellationToken: ct);
        return resp.Resource;
    }
}

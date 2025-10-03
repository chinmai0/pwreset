using Microsoft.Azure.Cosmos;
using VoiceReset.Functions.Models;
using User = VoiceReset.Functions.Models.User;

namespace VoiceReset.Functions.Data;

public sealed class UsersStore : IUsersStore
{
    private readonly Container _users;

    public UsersStore(ICosmosFactory cosmos) => _users = cosmos.Users;

    public async Task<User?> GetByEmailAsync(string email, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;

        // Partition key is /Email; id == Email in your seed data
        try
        {
            var resp = await _users.ReadItemAsync<User>(email, new PartitionKey(email), cancellationToken: ct);
            return resp.Resource;
        }
        catch (CosmosException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }
}

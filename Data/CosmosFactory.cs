using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;

namespace VoiceReset.Functions.Data;

public sealed class CosmosFactory : ICosmosFactory, IAsyncDisposable
{
    private readonly CosmosClient _client;
    public Container Users { get; }
    public Container PendingResets { get; }
    public Container Resets { get; }

    public CosmosFactory(IConfiguration cfg)
    {
        var conn = cfg["COSMOS_CONNECTION_STRING"] 
                   ?? throw new InvalidOperationException("COSMOS_CONNECTION_STRING missing");
        var dbName = cfg["COSMOS_DB"] 
                     ?? throw new InvalidOperationException("COSMOS_DB missing");
        var users = cfg["COSMOS_USERS_CONTAINER"] 
                    ?? throw new InvalidOperationException("COSMOS_USERS_CONTAINER missing");
        var pendingResets = cfg["COSMOS_RESETS_PENDING_CONTAINER"] 
                            ?? throw new InvalidOperationException("COSMOS_RESETS_PENDING_CONTAINER missing");
        var resets = cfg["COSMOS_RESETS_CONTAINER"] 
                     ?? throw new InvalidOperationException("COSMOS_RESETS_CONTAINER missing");

        _client = new CosmosClient(conn, new CosmosClientOptions
        {
            ConnectionMode = ConnectionMode.Gateway // stable for student accounts / firewalls
        });

        var db = _client.GetDatabase(dbName);
        Users         = db.GetContainer(users);
        PendingResets = db.GetContainer(pendingResets);
        Resets        = db.GetContainer(resets);
    }

    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        await Task.CompletedTask;
    }
}

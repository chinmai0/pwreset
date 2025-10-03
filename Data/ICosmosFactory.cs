using Microsoft.Azure.Cosmos;

namespace VoiceReset.Functions.Data;

public interface ICosmosFactory
{
    Container Users { get; }
    Container Resets { get; }
}

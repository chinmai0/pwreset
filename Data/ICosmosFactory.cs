using Microsoft.Azure.Cosmos;

namespace VoiceReset.Functions.Data;

public interface ICosmosFactory
{
    Container Users { get; }
    Container PendingResets { get; }  // Partition key: /UserEmail (before ticket number assigned)
    Container Resets { get; }  // Partition key: /ServiceNowTicketNumber (after ticket assigned)
}

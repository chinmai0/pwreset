using VoiceReset.Functions.Models;

namespace VoiceReset.Functions.Data;

public interface IResetsStore
{
    // Pending container operations (partition key: UserEmail)
    Task<PasswordResetRequest> CreatePendingAsync(PasswordResetRequest doc, CancellationToken ct = default);
    Task<PasswordResetRequest?> GetPendingByIdAsync(string id, string userEmail, CancellationToken ct = default);
    Task<PasswordResetRequest> ReplacePendingAsync(PasswordResetRequest doc, CancellationToken ct = default);
    Task<PasswordResetRequest?> GetLatestPendingForUserAsync(string userEmail, CancellationToken ct = default);
    Task DeletePendingAsync(string id, string userEmail, CancellationToken ct = default);

    // Main container operations (partition key: ServiceNowTicketNumber)
    Task<PasswordResetRequest> CreateAsync(PasswordResetRequest doc, CancellationToken ct = default);
    Task<PasswordResetRequest?> GetByIdAsync(string id, string ticketNumber, CancellationToken ct = default);
    Task<PasswordResetRequest> ReplaceAsync(PasswordResetRequest doc, CancellationToken ct = default);
    Task<PasswordResetRequest?> GetByIdAsync(string id, CancellationToken ct = default);
    Task<PasswordResetRequest?> GetByTicketNumberAsync(string ticketNumber, CancellationToken ct = default);
    Task<PasswordResetRequest?> GetLatestForUserInMainAsync(string userEmail, CancellationToken ct = default);

    // Migration from pending to main
    Task<PasswordResetRequest> MoveToMainContainerAsync(PasswordResetRequest doc, CancellationToken ct = default);
}

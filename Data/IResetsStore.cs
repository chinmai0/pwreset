using VoiceReset.Functions.Models;

namespace VoiceReset.Functions.Data;

public interface IResetsStore
{
    Task<PasswordResetRequest> CreateAsync(PasswordResetRequest doc, CancellationToken ct = default);
    Task<PasswordResetRequest?> GetByIdAsync(string id, string userEmail, CancellationToken ct = default);
    Task<PasswordResetRequest> ReplaceAsync(PasswordResetRequest doc, CancellationToken ct = default);
    Task<PasswordResetRequest?> GetByIdAsync(string id, CancellationToken ct = default);
    Task<PasswordResetRequest?> GetLatestForUserAsync(string userEmail, CancellationToken ct = default);

}

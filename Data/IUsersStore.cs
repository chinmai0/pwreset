using VoiceReset.Functions.Models;

namespace VoiceReset.Functions.Data;

public interface IUsersStore
{
    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
}

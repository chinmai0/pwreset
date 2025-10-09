namespace VoiceReset.Functions.Notifications;

public interface IEmailService
{
    /// <summary>
    /// Sends password retrieval link directly to user's secondary email.
    /// </summary>
    /// <returns>True if email was sent successfully, false otherwise.</returns>
    Task<bool> SendPasswordRetrievalLinkAsync(
        string requestId,
        string userEmail,
        string secondaryEmail,
        string passwordRetrievalUrl,
        DateTime expiresAtUtc,
        CancellationToken ct = default);
}


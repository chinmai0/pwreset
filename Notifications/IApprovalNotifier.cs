namespace VoiceReset.Functions.Notifications;

public interface IApprovalNotifier
{
    /// <summary>
    /// Notifies supervisor of password reset request.
    /// </summary>
    /// <returns>True if notification was sent successfully, false otherwise.</returns>
    Task<bool> NotifySupervisorAsync(
        string requestId,
        string userEmail,
        string supervisorEmail,
        string? secondaryEmail,
        string token,
        string passwordRetrievalUrl,
        DateTime requestedAtUtc,
        bool includePasswordRetrievalLink,
        CancellationToken ct = default);
}


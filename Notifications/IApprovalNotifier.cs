namespace VoiceReset.Functions.Notifications;

public interface IApprovalNotifier
{
    /// <summary>
    /// Notifies supervisor of password reset request.
    /// </summary>
    /// <returns>Tuple with success status and optional ServiceNow ticket number.</returns>
    Task<(bool Success, string? TicketNumber)> NotifySupervisorAsync(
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


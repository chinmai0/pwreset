namespace VoiceReset.Functions.Notifications;

public interface IApprovalNotifier
{
    Task NotifySupervisorAsync(
        string requestId,
        string userEmail,
        string supervisorEmail,
        string? secondaryEmail,
        string token,
        DateTime requestedAtUtc,
        CancellationToken ct = default);
}


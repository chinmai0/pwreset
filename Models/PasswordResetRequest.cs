using System.Text.Json.Serialization;
using Newtonsoft.Json;

namespace VoiceReset.Functions.Models;

public enum ResetStatus
{
    PendingApproval,
    Approved,
    Completed,
    Rejected,
    Expired
}

public sealed class AuditEntry
{
    [JsonPropertyName("ts")]
    public DateTime TsUtc { get; set; }

    [JsonPropertyName("who")]
    public string Who { get; set; } = "system";

    [JsonPropertyName("what")]
    public string What { get; set; } = default!;
}

public sealed class ApprovalInfo
{
    [JsonPropertyName("SupervisorEmail")]
    public string? SupervisorEmail { get; set; }

    [JsonPropertyName("ApprovedAtUtc")]
    public DateTime? ApprovedAtUtc { get; set; }

    [JsonPropertyName("ApproverIp")]
    public string? ApproverIp { get; set; }
}

public sealed class PasswordResetRequest
{
    // Cosmos document id
    [JsonProperty(PropertyName = "id")]
    [JsonPropertyName("id")]
    public string Id { get; set; } = default!;  // a GUID string

    // Partition key = /ServiceNowTicketNumber (for PasswordResetRequests1 container)
    // For PendingRequests container (before ticket created), partition key = /UserEmail
    [JsonPropertyName("UserEmail")]
    public string UserEmail { get; set; } = default!;

    [JsonPropertyName("EmployeeId")]
    public string? EmployeeId { get; set; }

    [JsonPropertyName("RequestedBy")]
    public string RequestedBy { get; set; } = default!;  // usually same as UserEmail

    [JsonPropertyName("RequestedAtUtc")]
    public DateTime RequestedAtUtc { get; set; }

    [JsonPropertyName("ServiceNowTicketNumber")]
    public string? ServiceNowTicketNumber { get; set; }

    [JsonPropertyName("Status")]
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public ResetStatus Status { get; set; } = ResetStatus.PendingApproval;

    // Token: store only a HASH (never raw)
    [JsonPropertyName("Token")]
    public string TokenHash { get; set; } = default!;    // e.g., "hashed:<algo>:<salt>:<hash>"

    [JsonPropertyName("TokenExpiresAtUtc")]
    public DateTime TokenExpiresAtUtc { get; set; }

    [JsonPropertyName("Approval")]
    public ApprovalInfo Approval { get; set; } = new();

    [JsonPropertyName("Audit")]
    public List<AuditEntry> Audit { get; set; } = new();

    // Optional idempotency helper for request creation
    [JsonPropertyName("IdempotencyKey")]
    public string? IdempotencyKey { get; set; }

    // Optional TTL (seconds) — enable TTL on the container if you want auto-expiry later
    [JsonPropertyName("ttl")]
    public int? TtlSeconds { get; set; }

    // One-time password delivery (Option B: one-time retrieval link)
    [JsonPropertyName("GeneratedPasswordHash")]
    public string? GeneratedPasswordHash { get; set; }  // Encrypted password for one-time retrieval

    [JsonPropertyName("PasswordGeneratedAtUtc")]
    public DateTime? PasswordGeneratedAtUtc { get; set; }  // When the password was generated

    [JsonPropertyName("PasswordExpiresAtUtc")]
    public DateTime? PasswordExpiresAtUtc { get; set; }  // When the password expires (for the actual AD/system password)

    [JsonPropertyName("PasswordRetrievalExpiresAtUtc")]
    public DateTime? PasswordRetrievalExpiresAtUtc { get; set; }  // Short TTL for password retrieval

    [JsonPropertyName("PasswordRetrievedAtUtc")]
    public DateTime? PasswordRetrievedAtUtc { get; set; }  // Track when password was viewed

    [JsonPropertyName("PasswordRetrievedFromIp")]
    public string? PasswordRetrievedFromIp { get; set; }  // Audit IP of retrieval
}

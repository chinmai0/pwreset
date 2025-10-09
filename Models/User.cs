using System.Text.Json.Serialization;
using Newtonsoft.Json; 

namespace VoiceReset.Functions.Models;

public sealed class User
{
    // Cosmos uses "id" as the document id
    [JsonProperty(PropertyName = "id")]
    [JsonPropertyName("id")]
    public string Id { get; set; } = default!;                // same as Email

    [JsonPropertyName("Email")]
    public string Email { get; set; } = default!;             // PK = /Email

    [JsonPropertyName("EmployeeId")]
    public string? EmployeeId { get; set; }

    [JsonPropertyName("SupervisorEmail")]
    public string SupervisorEmail { get; set; } = default!;

    [JsonPropertyName("SecondaryEmail")]
    public string? SecondaryEmail { get; set; }

    [JsonPropertyName("Department")]
    public string? Department { get; set; }

    [JsonPropertyName("FirstName")]
    public string? FirstName { get; set; }

    [JsonPropertyName("LastName")]
    public string? LastName { get; set; }
}

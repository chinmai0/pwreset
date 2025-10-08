using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using VoiceReset.Functions.Data;

namespace VoiceReset.Functions.Functions;

public sealed class UsersGet
{
    private readonly ILogger<UsersGet> _log;
    private readonly IUsersStore _users;
    private readonly JsonSerializerOptions _json;
    private static readonly Regex EmailRx =
        new(@"^[^\s@]+@[^\s@]+\.[^\s@]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public UsersGet(ILogger<UsersGet> log, IUsersStore users)
    {
        _log = log;
        _users = users;
        _json = new(JsonSerializerDefaults.Web);
    }

    public sealed record UserDto(string email, string? firstName, string? lastName, string supervisorEmail, string? secondaryEmail, string? department);

    [Function("UsersGet")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "users/{email}")]
        HttpRequestData req,
        string email,
        FunctionContext ctx)
    {
        // Route param comes URL-decoded by the worker. Normalize & validate.
        email = (email ?? "").Trim();
        if (!EmailRx.IsMatch(email) || email.Length > 256)
            return await BadRequest(req, "email is invalid");

        var u = await _users.GetByEmailAsync(email, ctx.CancellationToken);
        if (u is null)
            return await NotFound(req, $"User '{email}' not found");

        var res = req.CreateResponse(HttpStatusCode.OK);
        await res.WriteAsJsonAsync(
            new UserDto(
                email: u.Email,
                firstName: u.FirstName,
                lastName: u.LastName,
                supervisorEmail: u.SupervisorEmail,
                secondaryEmail: u.SecondaryEmail,
                department: u.Department),
            ctx.CancellationToken);
        return res;
    }

    private static async Task<HttpResponseData> BadRequest(HttpRequestData req, string msg)
    { var r = req.CreateResponse(HttpStatusCode.BadRequest); r.Headers.Add("Content-Type", "application/json"); await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); return r; }

    private static async Task<HttpResponseData> NotFound(HttpRequestData req, string msg)
    { var r = req.CreateResponse(HttpStatusCode.NotFound); r.Headers.Add("Content-Type", "application/json"); await r.WriteStringAsync($"{{\"error\":\"{msg}\"}}"); return r; }
}



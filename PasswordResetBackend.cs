using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace VoiceReset.Functions;

public class PasswordResetBackend
{
    private readonly ILogger<PasswordResetBackend> _logger;

    public PasswordResetBackend(ILogger<PasswordResetBackend> logger)
    {
        _logger = logger;
    }

    [Function("PasswordResetBackend")]
    public IActionResult Run([HttpTrigger(AuthorizationLevel.Function, "get", "post")] HttpRequest req)
    {
        _logger.LogInformation("C# HTTP trigger function processed a request.");
        return new OkObjectResult("Welcome to Azure Functions!");
    }
}
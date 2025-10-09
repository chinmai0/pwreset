using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;


using VoiceReset.Functions.Data;
using VoiceReset.Functions.Security;
using VoiceReset.Functions.Notifications;   


var builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();

builder.Services
    .AddApplicationInsightsTelemetryWorkerService()
    .ConfigureFunctionsApplicationInsights();


// Cosmos factory + stores
builder.Services.AddSingleton<ICosmosFactory, CosmosFactory>();
builder.Services.AddSingleton<IUsersStore, UsersStore>();
builder.Services.AddSingleton<IResetsStore, ResetsStore>();

// Security services
builder.Services.AddSingleton<ITokenHasher, Pbkdf2TokenHasher>();
builder.Services.AddSingleton<IPasswordGenerator, SecurePasswordGenerator>();
builder.Services.AddSingleton<IPasswordEncryptor, AesPasswordEncryptor>();

// Notifications / ServiceNow / Email
builder.Services.AddHttpClient();
builder.Services.AddSingleton<IApprovalNotifier, ServiceNowApprovalNotifier>();
builder.Services.AddSingleton<IEmailService, AzureCommunicationEmailService>();

// existing: builder.Services.AddFunctionsWorkerDefaults();
builder.Services.AddFunctionsWorkerDefaults();

builder.Build().Run();

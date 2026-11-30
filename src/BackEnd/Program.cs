using System.Reflection;
using YoFi.V3.Application;
using YoFi.V3.BackEnd.Setup;
using YoFi.V3.BackEnd.Startup;
using YoFi.V3.Controllers.Extensions;
using YoFi.V3.Controllers.Tenancy;
using NuxtIdentity.AspNetCore.Extensions;
using Microsoft.AspNetCore.Identity;
using static DotNetNuxt.Hosting.Logging.BootLoggerExtensions;
using static DotNetNuxt.Hosting.VersionHelpers;
using DotNetNuxt.Abstractions.Options;
using DotNetNuxt.Hosting;
using DotNetNuxt.Hosting.Logging;

ILogger? logger = default;
try
{
    //
    // Set up Startup logger
    //

    logger = CreateStandardBootLogger();
    logger.LogStarting(
        Assembly.GetExecutingAssembly().FullName ?? "Unknown",
        Environment.ProcessId,
        Environment.CurrentManagedThreadId);

    //
    // Set up Web application
    //
    var builder = WebApplication.CreateBuilder(args);

    // Add site-specific config option
    builder.Configuration.AddTomlFile("config.toml", optional: true, reloadOnChange: true);

    // Add Key Vault config source, if configured
    builder.Configuration.SetupAzureKeyVault(logger);

    // Configure application logging
    // TODO: Would be better to get the logging configuration from the app settings rather than hardcoding here
    builder.Logging.AddTerseConsoleLogFormatter(options => { options.IncludeScopes = false; options.IncludeTraceId = true; });

    // Add service defaults & Aspire client integrations.
    builder.AddServiceDefaults(logger);

    // Retrieve app version from the assembly
    var version = GetVersion(typeof(Program).Assembly);
    logger.LogVersion(version);

    // Add the usual Startup options
    StartupOptions startupOptions = builder.AddStandardStartupOptions();

    //
    // Add services to the container
    //
    logger.LogCheckpointReached("Adding Services");

    builder.Services.AddControllers();
    builder.Services.AddProblemDetails();
    builder.Services.AddControllerServices(version);
    builder.Services.AddApiDocumentation();
    builder.Services.AddApplicationFeatures();
    builder.Services.AddDatabase(builder.Configuration, builder.Environment, logger);
    builder.Services.AddIdentityConfiguration(builder.Configuration);
    builder.Services.AddTenancy();
    builder.Services.AddStandardCorsPolicy(startupOptions.AllowedCorsOrigins);

    logger.LogCheckpointReached("Added All Services");

    //
    // Build and configure the app
    //

    var app = builder.Build();
    logger.LogCheckpointReached("Built Application");

    // Prepare the database
    app.Services.MigrateAsNeeded(app.Environment);
    logger.LogCheckpointReached("Prepared Database");

    await app.SeedNuxtIdentityAsync<IdentityUser>();
    logger.LogCheckpointReached("Completed NuxtIdentity Seeding");

    // Configure the HTTP request pipeline
    app.ConfigureMiddlewarePipeline(startupOptions, logger);
    logger.LogCheckpointReached("Configured Middleware Pipeline");

    logger.LogOkEnvironment(app.Environment.EnvironmentName);

    app.Run();

    logger.LogApplicationStopped();

}
catch (Exception ex)
{
    if (logger is not null)
    {
        logger.LogStartupFailed(ex);
    }
    else
    {
        Console.WriteLine("CRITICAL: Failed to start application");
        Console.WriteLine(ex.ToString());
    }

    // Re-throw to ensure WebApplicationFactory tests can detect startup failures
    throw;
}

// Make Program class accessible to WebApplicationFactory for testing
public partial class Program { }

using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using HQSCare.Api;
using HQSCare.Api.ForwardedHeaders;
using HQSCare.Application;
using HQSCare.Infrastructure;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
    .CreateBootstrapLogger();

try
{
    // Use the generator's entry assembly, not application arguments or runtime configuration.
    var isDocumentGenerationRun = Assembly.GetEntryAssembly()?.GetName().Name is "GetDocument.Insider" or "dotnet-getdocument";

    var builder = WebApplication.CreateBuilder(args);

    if (isDocumentGenerationRun && string.IsNullOrWhiteSpace(builder.Configuration["Jwt:Key"]))
    {
        builder.Configuration["Jwt:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    }

    if (isDocumentGenerationRun && string.IsNullOrWhiteSpace(builder.Configuration["WorkerJwt:Issuer"]))
    {
        builder.Configuration["WorkerJwt:Issuer"] = "HQSCare.WorkerPortal";
        builder.Configuration["WorkerJwt:WorkerJoin:Audience"] = "HQSCare.WorkerJoin";
        builder.Configuration["WorkerJwt:WorkerJoin:LifetimeMinutes"] = "5";
        builder.Configuration["WorkerJwt:WorkerJoin:ActiveKid"] = "docgen-join-1";
        builder.Configuration["WorkerJwt:WorkerJoin:Keys:0:Kid"] = "docgen-join-1";
        builder.Configuration["WorkerJwt:WorkerJoin:Keys:0:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        builder.Configuration["WorkerJwt:WorkerRecovery:Audience"] = "HQSCare.WorkerRecovery";
        builder.Configuration["WorkerJwt:WorkerRecovery:LifetimeMinutes"] = "15";
        builder.Configuration["WorkerJwt:WorkerRecovery:ActiveKid"] = "docgen-recovery-1";
        builder.Configuration["WorkerJwt:WorkerRecovery:Keys:0:Kid"] = "docgen-recovery-1";
        builder.Configuration["WorkerJwt:WorkerRecovery:Keys:0:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        builder.Configuration["WorkerJwt:WorkerTask:Audience"] = "HQSCare.WorkerTask";
        builder.Configuration["WorkerJwt:WorkerTask:LifetimeHours"] = "8";
        builder.Configuration["WorkerJwt:WorkerTask:ActiveKid"] = "docgen-task-1";
        builder.Configuration["WorkerJwt:WorkerTask:Keys:0:Kid"] = "docgen-task-1";
        builder.Configuration["WorkerJwt:WorkerTask:Keys:0:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    }

    // Document generation never sends mail; a placeholder keeps the required-origin validator satisfied for that run only.
    if (isDocumentGenerationRun && string.IsNullOrWhiteSpace(builder.Configuration["Frontend:BaseUrl"]))
    {
        builder.Configuration["Frontend:BaseUrl"] = "https://localhost";
    }

    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services.AddApplication();
#if NAME_KEY_ENFORCE
    builder.Services.AddNameKeyEnforceInfrastructure(builder.Configuration, builder.Environment, isDocumentGenerationRun);
#else
    builder.Services.AddInfrastructure(builder.Configuration, builder.Environment, isDocumentGenerationRun);
#endif
    builder.Services.AddPresentation(builder.Configuration);

    var app = builder.Build();

    var knownProxiesOptions = app.Services.GetRequiredService<IOptions<KnownProxiesOptions>>().Value;
    if (knownProxiesOptions.KnownProxies.Count > 0)
    {
        app.UseForwardedHeaders();
    }

    app.UseSerilogRequestLogging();

    app.UseExceptionHandler();
    app.UseStatusCodePages(async statusCodeContext =>
    {
        var httpContext = statusCodeContext.HttpContext;
        var options = httpContext.RequestServices.GetRequiredService<IOptions<ProblemDetailsOptions>>().Value;

        var problemDetails = new ProblemDetails
        {
            Status = httpContext.Response.StatusCode
        };

        var problemContext = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problemDetails
        };

        options.CustomizeProblemDetails?.Invoke(problemContext);

        await Results.Problem(problemContext.ProblemDetails).ExecuteAsync(httpContext);
    });

    if (!app.Environment.IsDevelopment())
    {
        app.UseHsts();
    }

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        app.UseSwaggerUI(c =>
        {
            c.SwaggerEndpoint("/openapi/v1.json", "HQSCare API v1");
            c.RoutePrefix = "swagger";
        });
    }

    app.UseHttpsRedirection();
    app.UseCors("FrontendPolicy");

    app.UseRateLimiter();

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();

    if (!isDocumentGenerationRun)
    {
        app.Services.GetRequiredService<IStartupValidator>().Validate();

        DatabaseConfigurationValidator.ValidateDefaultConnection(app.Configuration);

#if NAME_KEY_DROP
        await NameKeyDropStartup.VerifyAsync(app.Services, app.Lifetime.ApplicationStopping);
#elif NAME_KEY_ENFORCE
        await NameKeyEnforceStartup.VerifyAsync(app.Services, app.Lifetime.ApplicationStopping);
#else
        await NameKeyBridgeStartup.VerifyAsync(app.Services, app.Lifetime.ApplicationStopping);
#endif
        _ = app.Services.GetRequiredService<StackExchange.Redis.IConnectionMultiplexer>();

        using var scope = app.Services.CreateScope();
#if !NAME_KEY_ENFORCE && !NAME_KEY_DROP
        var initialiser = scope.ServiceProvider.GetRequiredService<ApplicationDbContextInitialiser>();
        await initialiser.InitialiseAsync();
#endif

        var retention = scope.ServiceProvider.GetRequiredService<AuditIpRetentionCoordinator>();
        await retention.EnsureStartupAsync(app.Lifetime.ApplicationStopping);
    }

    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Host terminated unexpectedly");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}

public partial class Program
{
    protected Program() { }
}

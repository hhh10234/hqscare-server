using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Security;
using HQSCare.Infrastructure.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace HQSCare.Api.IntegrationTests.Common;

public class CustomWebApplicationFactory(
    string? redisKeyPrefix = null,
    int permitLimit = 1000,
    string? seedAdminUsername = CustomWebApplicationFactory.DefaultTestAdminUsername,
    string? seedAdminEmail = CustomWebApplicationFactory.DefaultTestAdminEmail,
    string? seedAdminPassword = CustomWebApplicationFactory.DefaultTestAdminPassword,
    TimeProvider? timeProvider = null,
    string? jwtKey = null,
    string environment = "Development",
    string? redisConnectionString = null,
    bool enablePasswordResetWorker = false,
    bool enableSecurityOperationWorker = false,
    bool enableWorkerPiiRetentionWorker = false,
    bool enableSeasonalCarePlanProcessor = false,
    bool enableReminderJobs = false)
    : WebApplicationFactory<Program>
{
    static CustomWebApplicationFactory()
    {
        Environment.SetEnvironmentVariable("DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE", "false");
    }

#if NAME_KEY_DROP
    internal const string IntegrationDatabaseName = "HQSCareDropRuntime_IntegrationTests";
#elif NAME_KEY_ENFORCE
    internal const string IntegrationDatabaseName = "HQSCareEnforceRuntime_IntegrationTests";
#else
    internal const string IntegrationDatabaseName = "HQSCareDb_IntegrationTests";
#endif
    public const string DefaultIntegrationConnectionString =
        "Server=localhost\\SQLEXPRESS;Database=" + IntegrationDatabaseName + ";Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

    public const string DefaultTestAdminUsername = "test_admin";
    public const string DefaultTestAdminEmail = "test_admin@hqscare.com";
    public const string DefaultTestAdminPassword = "TestAdmin@123456!";

    public string? SeedAdminUsername { get; set; } = seedAdminUsername;
    public string? SeedAdminEmail { get; set; } = seedAdminEmail;
    public string? SeedAdminPassword { get; set; } = seedAdminPassword;

    public string JwtKey { get; } = jwtKey ?? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    public FakeSmtpEmailSender FakeSmtpSender { get; } = new();
    public const string FrontendBaseUrl = "https://app.hqscare.test";
    public PublicationTestInterceptor PublicationInterceptor { get; } = new();
    public SafePlanUniqueFailureObserver PlanUniqueObserver { get; } = new();
    public bool EnablePasswordResetWorker { get; set; } = enablePasswordResetWorker;
    public bool EnableSecurityOperationWorker { get; set; } = enableSecurityOperationWorker;
    public bool EnableWorkerPiiRetentionWorker { get; set; } = enableWorkerPiiRetentionWorker;
    public bool EnableSeasonalCarePlanProcessor { get; set; } = enableSeasonalCarePlanProcessor;
    public bool EnableReminderJobs { get; set; } = enableReminderJobs;

    public Func<string, Task>? OnVerifyAndConsumeCodeHook { get; set; }
    public Func<string, int, int, Task>? OnBeforeActivateCodeHook { get; set; }

    private readonly string _redisKeyPrefix = redisKeyPrefix ?? $"hqscare:test:{Guid.NewGuid():N}";
    private readonly int _permitLimit = permitLimit;
    private readonly TimeProvider? _timeProvider = timeProvider;
    private readonly string _environment = environment;
    private readonly string _redisConnectionString = redisConnectionString ?? GetIntegrationRedisEndpoint();

    public static string GetIntegrationRedisEndpoint() =>
        ResolveIntegrationRedisEndpoint(Environment.GetEnvironmentVariable("HQSCARE_TEST_REDIS_ENDPOINT"));

    internal static string ResolveIntegrationRedisEndpoint(string? endpoint) => endpoint switch
    {
        null => "localhost:6379",
        "localhost:6379" or "127.0.0.1:6380" => endpoint,
        _ => throw new InvalidOperationException(
            "HQSCARE_TEST_REDIS_ENDPOINT must select an approved local integration test Redis endpoint.")
    };

    public static string GetIntegrationConnectionString()
    {
        var envConn = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        var connectionString = !string.IsNullOrWhiteSpace(envConn)
            ? envConn
            : DefaultIntegrationConnectionString;

        AssertSafeIntegrationTestDatabase(connectionString);
        return connectionString;
    }

    public static void AssertSafeIntegrationTestDatabase(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var isApprovedEndpoint = string.Equals(builder.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(builder.DataSource, "localhost\\SQLEXPRESS", StringComparison.OrdinalIgnoreCase);
        if (!isApprovedEndpoint ||
            !string.IsNullOrEmpty(builder.FailoverPartner) ||
            !string.IsNullOrEmpty(builder.AttachDBFilename) ||
            !string.Equals(builder.InitialCatalog, IntegrationDatabaseName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Refusing execution: Use localhost or localhost\\SQLEXPRESS and database {IntegrationDatabaseName}, without failover or attach.");
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        // Legacy fixtures opt into scoped publication explicitly through their service overrides.
        builder.UseSetting("VietGap:UseOrchardScopes", "false");
        // These hosts use Development with a shared SQL fixture. Only explicit test writers may poll.
        builder.UseSetting("StorageTelemetryWriter:Enabled", "false");
        builder.UseSetting("StorageTelemetryWriter:InitializeEmptyLedger", "false");
        builder.UseSetting("ConnectionStrings:DefaultConnection", GetIntegrationConnectionString());
        builder.UseSetting("ConnectionStrings:Redis", _redisConnectionString);
        builder.UseSetting("Jwt:Key", JwtKey);
        builder.UseSetting("Redis:KeyPrefix", _redisKeyPrefix);
        builder.UseSetting("Frontend:BaseUrl", FrontendBaseUrl);
        builder.UseSetting("RateLimiting:Policies:Login:PermitLimit", _permitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:Policies:RefreshToken:PermitLimit", _permitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:Policies:PasswordResetRequest:PermitLimit", _permitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:Policies:PasswordResetConfirm:PermitLimit", _permitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:Policies:RecoveryEmailRequest:PermitLimit", _permitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:Policies:RecoveryEmailConfirm:PermitLimit", _permitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:Policies:AccessResetConfirm:PermitLimit", _permitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("SeedAdmin:Username", SeedAdminUsername ?? string.Empty);
        builder.UseSetting("SeedAdmin:Email", SeedAdminEmail ?? string.Empty);
        builder.UseSetting("SeedAdmin:Password", SeedAdminPassword ?? string.Empty);

        builder.ConfigureAppConfiguration((_, config) =>
        {
            foreach (var jsonSource in config.Sources.OfType<JsonConfigurationSource>())
            {
                jsonSource.ReloadOnChange = false;
            }

            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["WorkerJwt:Issuer"] = "HQSCare.WorkerPortal",
                ["WorkerJwt:WorkerJoin:Audience"] = "HQSCare.WorkerJoin",
                ["WorkerJwt:WorkerJoin:LifetimeMinutes"] = "5",
                ["WorkerJwt:WorkerJoin:ActiveKid"] = "join-kid-default-1",
                ["WorkerJwt:WorkerJoin:Keys:0:Kid"] = "join-kid-default-1",
                ["WorkerJwt:WorkerJoin:Keys:0:Key"] = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("WorkerJoin-Default-Test-Key-32B!")),
                ["WorkerJwt:WorkerRecovery:Audience"] = "HQSCare.WorkerRecovery",
                ["WorkerJwt:WorkerRecovery:LifetimeMinutes"] = "15",
                ["WorkerJwt:WorkerRecovery:ActiveKid"] = "recovery-kid-default-1",
                ["WorkerJwt:WorkerRecovery:Keys:0:Kid"] = "recovery-kid-default-1",
                ["WorkerJwt:WorkerRecovery:Keys:0:Key"] = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("WorkerRecov-DefaultTest-Key-32B!")),
                ["WorkerJwt:WorkerTask:Audience"] = "HQSCare.WorkerTask",
                ["WorkerJwt:WorkerTask:LifetimeHours"] = "8",
                ["WorkerJwt:WorkerTask:ActiveKid"] = "task-kid-default-1",
                ["WorkerJwt:WorkerTask:Keys:0:Kid"] = "task-kid-default-1",
                ["WorkerJwt:WorkerTask:Keys:0:Key"] = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("WorkerTask-Default-Test-Key-32B!")),
            });
        });

        builder.ConfigureServices(services =>
        {
            // Ledger/dispatcher tests drive real batches explicitly; avoid background races in unrelated fixtures.
            var fe02Worker = services.FirstOrDefault(d => d.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService) &&
                d.ImplementationType?.Name == "Fe02NotificationWorker");
            if (fe02Worker is not null) { services.Remove(fe02Worker); }
            var storageWorker = services.FirstOrDefault(d => d.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService) &&
                d.ImplementationType?.Name == "StagedUploadMaintenanceWorker");
            if (storageWorker is not null) { services.Remove(storageWorker); }

            // JOB-05 can run during host startup and shares the request SQL interceptors.
            // Its integration tests invoke the real scoped executor directly.
            var protocolDeadlineWorker = services.FirstOrDefault(d => d.ServiceType == typeof(IHostedService) &&
                d.ImplementationType == typeof(MonitorMandatoryProtocolDeadlinesJob));
            if (protocolDeadlineWorker is not null) { services.Remove(protocolDeadlineWorker); }

            if (_timeProvider is not null)
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(_timeProvider);
            }

            services.RemoveAll<ISmtpEmailSender>();
            services.AddSingleton<ISmtpEmailSender>(FakeSmtpSender);
            var campaignClosureWorker = services.FirstOrDefault(d => d.ServiceType == typeof(IHostedService) &&
                d.ImplementationType == typeof(InputCampaignClosureWorker));
            if (campaignClosureWorker is not null)
            {
                services.Remove(campaignClosureWorker);
            }
            services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(PublicationInterceptor);
            services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(PlanUniqueObserver);

            if (!EnablePasswordResetWorker)
            {
                var workerDescriptor = services.FirstOrDefault(d =>
                    d.ServiceType == typeof(IHostedService) &&
                    d.ImplementationType == typeof(PasswordResetDeliveryWorker));

                if (workerDescriptor is not null)
                {
                    services.Remove(workerDescriptor);
                }
            }

            if (!EnableSecurityOperationWorker)
            {
                var workerDescriptor = services.FirstOrDefault(d =>
                    d.ServiceType == typeof(IHostedService) &&
                    d.ImplementationType == typeof(SecurityOperationReconciliationWorker));

                if (workerDescriptor is not null)
                {
                    services.Remove(workerDescriptor);
                }
            }

            if (!EnableWorkerPiiRetentionWorker)
            {
                var workerDescriptor = services.FirstOrDefault(d =>
                    d.ServiceType == typeof(IHostedService) &&
                    d.ImplementationType == typeof(WorkerPiiRetentionWorker));

                if (workerDescriptor is not null)
                {
                    services.Remove(workerDescriptor);
                }
            }

            if (!EnableSeasonalCarePlanProcessor)
            {
                var workerDescriptor = services.FirstOrDefault(d =>
                    d.ServiceType == typeof(IHostedService) &&
                    d.ImplementationType == typeof(SeasonalCarePlanEffectiveAdjustmentProcessor));

                if (workerDescriptor is not null)
                {
                    services.Remove(workerDescriptor);
                }
            }

            if (!EnableReminderJobs)
            {
                var reminderDescriptors = services
                    .Where(d => d.ServiceType == typeof(IHostedService)
                             && (d.ImplementationType == typeof(CareDueReminderJob)
                                 || d.ImplementationType == typeof(StageReviewReminderJob)
                                 || d.ImplementationType == typeof(SupplyDeadlineReminderJob)))
                    .ToList();

                foreach (var descriptor in reminderDescriptors)
                {
                    services.Remove(descriptor);
                }
            }

            var codeServiceDescriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IPasswordResetCodeService));
            if (codeServiceDescriptor is not null)
            {
                var originalFactory = codeServiceDescriptor.ImplementationFactory;
                var originalType = codeServiceDescriptor.ImplementationType;
                services.Remove(codeServiceDescriptor);
                services.AddScoped<IPasswordResetCodeService>(sp =>
                {
                    IPasswordResetCodeService inner;
                    if (originalFactory is not null)
                    {
                        inner = (IPasswordResetCodeService)originalFactory(sp);
                    }
                    else if (originalType is not null)
                    {
                        inner = (IPasswordResetCodeService)ActivatorUtilities.GetServiceOrCreateInstance(sp, originalType);
                    }
                    else
                    {
                        throw new InvalidOperationException("Could not resolve inner IPasswordResetCodeService");
                    }

                    return new HookablePasswordResetCodeService(inner, this);
                });
            }
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            ReleaseRetainedHostGraph(this);
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        ReleaseRetainedHostGraph(this);
        GC.SuppressFinalize(this);
    }

    private static void ReleaseRetainedHostGraph(WebApplicationFactory<Program> factory)
    {
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var baseType = typeof(WebApplicationFactory<Program>);

        if (baseType.GetField("_derivedFactories", Flags)?.GetValue(factory) is System.Collections.IList derivedList)
        {
            foreach (var item in derivedList)
            {
                if (item is WebApplicationFactory<Program> derived)
                {
                    ReleaseRetainedHostGraph(derived);
                }
            }

            derivedList.Clear();
        }

        if (baseType.GetField("_clients", Flags)?.GetValue(factory) is System.Collections.IList clientsList)
        {
            clientsList.Clear();
        }

        baseType.GetField("_server", Flags)?.SetValue(factory, null);
        baseType.GetField("_host", Flags)?.SetValue(factory, null);
        baseType.GetField("_configuration", Flags)?.SetValue(factory, null);

        if (factory is CustomWebApplicationFactory custom)
        {
            custom.OnVerifyAndConsumeCodeHook = null;
            custom.OnBeforeActivateCodeHook = null;
        }
    }

    private sealed class HookablePasswordResetCodeService(
        IPasswordResetCodeService inner,
        CustomWebApplicationFactory factory)
        : IPasswordResetCodeService
    {
        public Task<bool> TryAcquireCooldownAsync(string normalizedEmail, CancellationToken ct = default) =>
            inner.TryAcquireCooldownAsync(normalizedEmail, ct);

        public Task<bool> SetPendingCodeAsync(string normalizedEmail, int generation, int attemptNumber, string codeHash, CancellationToken ct = default) =>
            inner.SetPendingCodeAsync(normalizedEmail, generation, attemptNumber, codeHash, ct);

        public async Task<bool> ActivateCodeAsync(string normalizedEmail, int generation, int attemptNumber, CancellationToken ct = default)
        {
            if (factory.OnBeforeActivateCodeHook is not null)
            {
                await factory.OnBeforeActivateCodeHook(normalizedEmail, generation, attemptNumber);
            }

            return await inner.ActivateCodeAsync(normalizedEmail, generation, attemptNumber, ct);
        }

        public Task ClearPendingCodeAsync(string normalizedEmail, int generation, int attemptNumber, CancellationToken ct = default) =>
            inner.ClearPendingCodeAsync(normalizedEmail, generation, attemptNumber, ct);

        public async Task<PasswordResetVerifyResult> VerifyAndConsumeCodeAsync(string normalizedEmail, string codeHash, CancellationToken ct = default)
        {
            var result = await inner.VerifyAndConsumeCodeAsync(normalizedEmail, codeHash, ct);
            if (factory.OnVerifyAndConsumeCodeHook is not null)
            {
                await factory.OnVerifyAndConsumeCodeHook(normalizedEmail);
            }

            return result;
        }

        public Task<bool> IsGenerationActiveOrConsumedAsync(string normalizedEmail, int generation, CancellationToken ct = default) =>
            inner.IsGenerationActiveOrConsumedAsync(normalizedEmail, generation, ct);
    }
}

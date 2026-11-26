using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.CooperativeCoordination;
using HQSCare.Application.Features.Dashboards.OrchardOperational;
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Features.HarvestGrades;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.InputProducts;
using HQSCare.Application.Features.InventoryItems;
using HQSCare.Application.Features.MaterialConsumption;
using HQSCare.Application.Features.MemberOrchards;
using HQSCare.Application.Features.Notifications;
using HQSCare.Application.Features.OperationalCostSummaries;
using HQSCare.Application.Features.OperationalExpenses;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Application.Features.Units;
using HQSCare.Application.Features.Users;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.VarietyLifecycles;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Authentication;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Interceptors;
using HQSCare.Infrastructure.Persistence.Repositories;
using HQSCare.Infrastructure.Persistence.Services;
using HQSCare.Infrastructure.Security;
using HQSCare.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using HQSCare.Application.Features.InputCoordination;

namespace HQSCare.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment? environment = null)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<IClientIpProvider, ClientIpProvider>();

        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<DispatchDomainEventsInterceptor>();
        services.AddScoped<SoftDeleteGuardInterceptor>();
        services.AddScoped<InputCoordinationAuditInterceptor>();

        services.AddDbContext<ApplicationDbContext>((sp, options) =>
        {
            var auditableInterceptor = sp.GetRequiredService<AuditableEntityInterceptor>();
            var domainEventsInterceptor = sp.GetRequiredService<DispatchDomainEventsInterceptor>();
            var softDeleteGuardInterceptor = sp.GetRequiredService<SoftDeleteGuardInterceptor>();
            var extraInterceptors = sp.GetServices<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>();

            var config = sp.GetRequiredService<IConfiguration>();
            var connectionString = config.GetConnectionString("DefaultConnection");

            options.UseSqlServer(connectionString ?? string.Empty, sqlOptions =>
            {
                sqlOptions.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);
                sqlOptions.UseNetTopologySuite();
            })
            .AddInterceptors(auditableInterceptor, domainEventsInterceptor, softDeleteGuardInterceptor, sp.GetRequiredService<InputCoordinationAuditInterceptor>())
            .AddInterceptors(extraInterceptors);
        });

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ISecurityOperationStore, SecurityOperationStore>();
        services.AddScoped<ISecurityOperationDispatcher, SecurityOperationDispatcher>();
        services.AddScoped<SecurityOperationReconciliationQueries>();
        services.AddScoped<RedisSecurityOperationReceipts>();
        services.AddScoped<SecurityOperationReconciler>();
        services.AddHostedService<SecurityOperationReconciliationWorker>();
        services.AddScoped<IInputCoordinationRepository, InputCoordinationRepository>();
        services.AddScoped<IInputCoordinationQueries, InputCoordinationQueries>();
        services.AddScoped<IInputCoordinationTransactionManager, InputCoordinationTransactionManager>();
        services.AddScoped<IAuditIpRetentionStore, AuditIpRetentionStore>();
        services.AddScoped<AuditIpRetentionCoordinator>();
        services.AddHostedService<AuditIpRetentionWorker>();

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IDummyHashProvider, DummyHashProvider>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddJwtAuthentication(configuration);

        services.AddScoped<UserRepository>();
        services.AddScoped<IUserRepository>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IUserQueries>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IPasswordChangeRequirementQueries>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IMemberOrchardRepository, MemberOrchardRepository>();
        services.AddScoped<IFruitTypeRepository, FruitTypeRepository>();
        services.AddScoped<IFruitTypeQueries, FruitTypeQueries>();
        services.AddScoped<IInputProductRepository, InputProductRepository>();
        services.AddScoped<IInputProductQueries, InputProductQueries>();
        services.AddScoped<IInventoryItemRepository, InventoryItemRepository>();
        services.AddScoped<IInventoryItemQueries, InventoryItemQueries>();
        services.AddScoped<IUnitRepository, UnitRepository>();
        services.AddScoped<IUnitQueries, UnitQueries>();
        services.AddScoped<IVarietyRepository, VarietyRepository>();
        services.AddScoped<IVarietyQueries, VarietyQueries>();
        services.AddScoped<IMemberOrchardQueries, MemberOrchardQueries>();
        services.AddScoped<IChangeHistoryRepository, ChangeHistoryRepository>();
        services.AddScoped<IZoneRepository, ZoneRepository>();
        services.AddScoped<IPlantRepository, PlantRepository>();
        services.AddScoped<ZoneRepository>();
        services.AddScoped<IZoneRepository>(sp => sp.GetRequiredService<ZoneRepository>());
        services.AddScoped<IOrchardMapQueries>(sp => sp.GetRequiredService<ZoneRepository>());
        services.AddScoped<PlantRepository>();
        services.AddScoped<IPlantRepository>(sp => sp.GetRequiredService<PlantRepository>());
        services.AddScoped<IPlantQueries>(sp => sp.GetRequiredService<PlantRepository>());
        services.AddScoped<IPlantingRowRepository, PlantingRowRepository>();
        services.AddScoped<IPlantPositionRepository, PlantPositionRepository>();
        services.AddScoped<IPlantPositionQueries, PlantPositionQueries>();
        services.AddSingleton<IGeodeticDistanceCalculator, GeodeticDistanceCalculator>();
        services.AddScoped<IChangeHistoryRepository, ChangeHistoryRepository>();
        services.AddScoped<IOrchardQueries, OrchardQueries>();
        services.AddScoped<ISpatialTransactionManager, SpatialTransactionManager>();
        services.AddScoped<IPublicationTransactionManager, PublicationTransactionManager>();
        services.AddScoped<IOperationalExpenseRepository, OperationalExpenseRepository>();
        services.AddScoped<IOperationalExpenseQueries, OperationalExpenseQueries>();
        services.AddScoped<IOperationalCostSummaryQueries, OperationalCostSummaryQueries>();
        services.AddScoped<IMaterialConsumptionQueries, MaterialConsumptionQueries>();
        services.AddScoped<IVarietyLifecycleRepository, VarietyLifecycleRepository>();
        services.AddScoped<IVarietyLifecycleQueries, VarietyLifecycleQueries>();
        services.AddScoped<ICropSeasonRepository, CropSeasonRepository>();
        services.AddScoped<ICropSeasonQueries, CropSeasonQueries>();
        services.AddScoped<IPasswordResetRepository, PasswordResetRepository>();
        services.AddScoped<IWorkerRepository, WorkerRepository>();
        services.AddScoped<ICareTaskRepository, CareTaskRepository>();
        services.AddScoped<ICareTaskQueries, CareTaskQueries>();
        services.AddScoped<IInspectionResultRepository, InspectionResultRepository>();
        services.AddScoped<IFindingRepository, FindingRepository>();
        services.AddScoped<IHarvestGradeRepository, HarvestGradeRepository>();
        services.AddScoped<IHarvestGradeQueries, HarvestGradeQueries>();
        services.AddScoped<IHarvestRecordRepository, HarvestRecordRepository>();
        services.AddScoped<IHarvestRecordQueries, HarvestRecordQueries>();
        services.AddScoped<IRevenueTransactionRepository, RevenueTransactionRepository>();
        services.AddScoped<ISeasonProductionSummaryRepository, SeasonProductionSummaryRepository>();
        services.AddScoped<IInputCampaignRepository, InputCampaignRepository>();
        services.AddScoped<ISupplierDeliveryRepository, SupplierDeliveryRepository>();
        services.AddScoped<IInputHandoverRepository, InputHandoverRepository>();
        services.AddScoped<IOutputContractRepository, OutputContractRepository>();
        services.AddScoped<IOrchardSupplyRequestRepository, OrchardSupplyRequestRepository>();
        services.AddScoped<IDeliveryLotRepository, DeliveryLotRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<INotificationQueries, NotificationQueries>();
        services.AddScoped<IRecordDetailQueries, RecordDetailQueries>();
        services.AddScoped<IOrchardDashboardQueries, OrchardDashboardQueries>();
        services.AddScoped<ICooperativeDashboardQueries, CooperativeDashboardQueries>();
        services.AddScoped<ICropSeasonComparisonQueries, CropSeasonComparisonQueries>();
        services.AddScoped<ISeasonProductionSummaryQueries, SeasonProductionSummaryQueries>();
        services.AddScoped<ISeasonProductionSummaryPublisher, SeasonProductionSummaryPublisher>();

        services.AddScoped<ApplicationDbContextInitialiser>();

        services.AddSingleton<IConnectionMultiplexer>(sp =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            var redisConnectionString = config.GetConnectionString("Redis")
                ?? config["Redis:ConnectionString"];

            if (string.IsNullOrWhiteSpace(redisConnectionString))
            {
                throw new InvalidOperationException(
                    "Redis connection string is missing. Configure 'ConnectionStrings:Redis' or refer to 'docs/redis-setup.md'.");
            }

            var redisConfigOptions = ConfigurationOptions.Parse(redisConnectionString);
            redisConfigOptions.AbortOnConnectFail = true;
            redisConfigOptions.ConnectTimeout = 5000;
            var endpoints = string.Join(", ", redisConfigOptions.EndPoints);

            try
            {
                return ConnectionMultiplexer.Connect(redisConfigOptions);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Failed to connect to Redis at '{endpoints}'. Ensure Redis is running or refer to 'docs/redis-setup.md'.", ex);
            }
        });

        services.Configure<RedisOptions>(options =>
        {
            configuration.GetSection(RedisOptions.SectionName).Bind(options);
            if (string.IsNullOrWhiteSpace(options.KeyPrefix))
            {
                var envName = environment?.EnvironmentName ?? "Development";
                options.KeyPrefix = $"hqscare:{envName}";
            }
        });

        services.Configure<SecurityOperationOptions>(configuration.GetSection(SecurityOperationOptions.SectionName));
        services.AddSingleton<IValidateOptions<SecurityOperationOptions>, SecurityOperationOptionsValidator>();
        services.AddOptions<SecurityOperationOptions>().ValidateOnStart();

        services.Configure<LockoutOptions>(configuration.GetSection(LockoutOptions.SectionName));
        services.AddSingleton<IValidateOptions<LockoutOptions>, LockoutOptionsValidator>();
        services.AddOptions<LockoutOptions>().ValidateOnStart();

        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));
        services.AddSingleton<IValidateOptions<SmtpOptions>, SmtpOptionsValidator>();
        services.AddOptions<SmtpOptions>().ValidateOnStart();

        services.Configure<FrontendOptions>(configuration.GetSection(FrontendOptions.SectionName));
        services.AddSingleton<IValidateOptions<FrontendOptions>, FrontendOptionsValidator>();
        services.AddOptions<FrontendOptions>().ValidateOnStart();

        services.Configure<SeedAdminOptions>(configuration.GetSection(SeedAdminOptions.SectionName));

        services.AddScoped<ILoginAttemptService, RedisLoginAttemptService>();
        services.AddScoped<ITokenRevocationService, RedisTokenRevocationService>();
        services.AddScoped<IPasswordResetCodeService, RedisPasswordResetCodeService>();
        services.AddSingleton<RedisEmailCodeChallengeStore>();
        services.AddScoped<IRecoveryEmailChangeService, RedisRecoveryEmailChangeService>();
        services.AddScoped<IEmailVerificationService, RedisEmailVerificationService>();
        services.AddScoped<IPasswordChangeGateService, RedisPasswordChangeGateService>();
        services.AddScoped<ISmtpEmailSender, SmtpEmailSender>();
        services.AddScoped<IAccessResetTokenService, RedisAccessResetTokenService>();
        services.AddScoped<IAccessResetMail, AccessResetMail>();
        services.AddHostedService<PasswordResetDeliveryWorker>();

        return services;
    }
}

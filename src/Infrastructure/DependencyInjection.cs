using Azure.Identity;
using Azure.ResourceManager;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareSchedule;
using HQSCare.Application.Features.CareTasks;
using HQSCare.Application.Features.Allocations;
using HQSCare.Application.Features.Commitments;
using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.CooperativeCoordination;
using HQSCare.Application.Features.Dashboards.OrchardOperational;
using HQSCare.Application.Features.Findings;
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Features.HarvestGrades;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.InputCoordination;
using HQSCare.Application.Features.Fulfillment;
using HQSCare.Application.Features.InputProducts;
using HQSCare.Application.Features.Inspections;
using HQSCare.Application.Features.InventoryItems;
using HQSCare.Application.Features.MaterialConsumption;
using HQSCare.Application.Features.MemberOrchards;
using HQSCare.Application.Features.Notifications;
using HQSCare.Application.Features.OperationalCostSummaries;
using HQSCare.Application.Features.OperationalExpenses;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.ProtocolCompliance;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Application.Features.SupplyRequests;
using HQSCare.Application.Features.SupplementaryRequests;
using HQSCare.Application.Features.Units;
using HQSCare.Application.Features.Users;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.VarietyLifecycles;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Authentication;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Options;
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

namespace HQSCare.Infrastructure;

public static class DependencyInjection
{
#if !NAME_KEY_DROP
    public static IServiceCollection AddNameKeyEnforceInfrastructure(this IServiceCollection services,
        IConfiguration configuration, IHostEnvironment environment, bool isDocumentGenerationRun)
    {
        services.AddInfrastructure(configuration, environment, isDocumentGenerationRun);
        services.AddScoped<IFruitTypeLegacyCodes>(sp => new FruitTypeRepository(sp.GetRequiredService<ApplicationDbContext>(), CatalogNameLookupProfile.Enforce));
        services.AddScoped<IVarietyLegacyCodes>(sp => new VarietyRepository(sp.GetRequiredService<ApplicationDbContext>(), CatalogNameLookupProfile.Enforce));
        return services;
    }
#endif

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment? environment = null,
        bool isDocumentGenerationRun = false)
    {
        services.AddScoped<IContractUploadClaims, HQSCare.Infrastructure.Storage.ContractUploadClaims>();
        services.AddScoped<IStagedContractUploads, HQSCare.Infrastructure.Storage.StagedContractUploads>();
        services.AddScoped<IStagedContractUploadCleanup, HQSCare.Infrastructure.Storage.StagedContractUploadCleanup>();
        services.AddSingleton<HQSCare.Infrastructure.Storage.StagedUploadMaintenanceCursor>();
        services.AddScoped<IStagedUploadMaintenance, HQSCare.Infrastructure.Storage.StagedUploadMaintenance>();
        services.AddScoped<IStagedContractUploadReconciliation, HQSCare.Infrastructure.Storage.StagedContractUploadReconciliation>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IConfiguration>().GetSection("ContractStorage").Get<HQSCare.Infrastructure.Storage.ContractStorageOptions>()
                ?? throw new InvalidOperationException("ContractStorage configuration is required for real attachment operations.");
            options.Validate();
            Azure.Core.TokenCredential credential = options.CredentialMode == "AzureCli"
                ? new Azure.Identity.AzureCliCredential() : new Azure.Identity.ManagedIdentityCredential(Azure.Identity.ManagedIdentityId.SystemAssigned);
            return new Azure.Storage.Blobs.BlobServiceClient(new Uri(options.ServiceUri), credential);
        });
        services.AddSingleton<IContractFileInventory>(sp => sp.GetRequiredService<HQSCare.Infrastructure.Storage.AzureContractFileStorage>());
        services.AddSingleton<IContractFileMetadataReader>(sp => sp.GetRequiredService<HQSCare.Infrastructure.Storage.AzureContractFileStorage>());
        services.AddSingleton<IContractFileStorage>(sp => sp.GetRequiredService<HQSCare.Infrastructure.Storage.AzureContractFileStorage>());
        services.AddSingleton<HQSCare.Infrastructure.Storage.AzureContractFileStorage>(sp =>
        {
            var options = sp.GetRequiredService<IConfiguration>().GetSection("ContractStorage").Get<HQSCare.Infrastructure.Storage.ContractStorageOptions>()
                ?? throw new InvalidOperationException("ContractStorage configuration is required for real attachment operations.");
            options.Validate();
            return new HQSCare.Infrastructure.Storage.AzureContractFileStorage(
                sp.GetRequiredService<Azure.Storage.Blobs.BlobServiceClient>().GetBlobContainerClient(options.Container), options.OwnedPrefix);
        });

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

        services.AddScoped<IDbContextFactory<ApplicationDbContext>>(sp =>
            new ScopedApplicationDbContextFactory(sp.GetRequiredService<DbContextOptions<ApplicationDbContext>>()));

        services.AddScoped<SupplementaryRequestContext>();
        services.AddScoped<ISupplementaryRequestContext>(sp => sp.GetRequiredService<SupplementaryRequestContext>());
        services.AddScoped<ISupplementaryRequestRepository>(sp => sp.GetRequiredService<SupplementaryRequestContext>());
        services.AddScoped<ISupplementaryRequestQueries, SupplementaryRequestQueries>();
        services.AddScoped<IInspectionMutationContext, InspectionMutationContext>();
        services.AddScoped<IDeliveryLotQueries, DeliveryLotQueries>();
        services.AddScoped<IDeliveryMutationContext, DeliveryMutationContext>();
        services.AddScoped<IContractAllocationRepository, ContractAllocationRepository>();
        services.AddScoped<IAllocationPreviewService, AllocationPreviewService>();
        services.AddScoped<IContractCommitmentQueries, ContractCommitmentQueries>();
        services.AddScoped<HQSCare.Application.Features.OfferResponses.IOfferResponseContext, OfferResponseContext>();
        services.AddScoped<CommitmentMutationContext>();
        services.AddScoped<ICommitmentMutationContext>(sp => sp.GetRequiredService<CommitmentMutationContext>());
        services.AddScoped<IOutputCommitmentRepository>(sp => sp.GetRequiredService<CommitmentMutationContext>());
        services.AddScoped<ICommitmentQueries, CommitmentQueries>();
        services.AddScoped<ISupplyRequestMutationStore, SupplyRequestMutationStore>();
        services.AddScoped<ISupplyRequestQueries, SupplyRequestQueries>();
        services.AddScoped<ISupplyRequestItemCatalog, SupplyRequestQueries>();
        services.AddScoped<IOutputContractQueries, OutputContractQueries>();
        services.AddScoped<IOutputContractAttachmentQueries, OutputContractAttachmentQueries>();
        services.AddScoped<ContractAmendmentStore>();
        services.AddScoped<IContractAmendmentStore>(sp => sp.GetRequiredService<ContractAmendmentStore>());
        services.AddScoped<IContractAmendmentQueries>(sp => sp.GetRequiredService<ContractAmendmentStore>());
        services.AddScoped<IOutputContractCompletionReads, OutputContractCompletionReads>();
        services.AddScoped<IOutputContractClosureStore, OutputContractClosureStore>();
        services.AddScoped<IFe02NotificationDispatcher, Fe02NotificationDispatcher>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<ISecurityOperationStore, SecurityOperationStore>();
        services.AddScoped<ISecurityOperationDispatcher, SecurityOperationDispatcher>();
        services.AddScoped<SecurityOperationReconciliationQueries>();
        services.AddScoped<RedisSecurityOperationReceipts>();
        services.AddScoped<SecurityOperationReconciler>();
        services.AddScoped<IInputCoordinationRepository, InputCoordinationRepository>();
        services.AddScoped<IInputCoordinationQueries, InputCoordinationQueries>();
        services.AddScoped<IInputCoordinationExports, InputCoordinationExportQueries>();
        services.AddScoped<ICoordinationDocuments, CoordinationDocuments>();
        services.AddScoped<IExpiredInputCampaigns, ExpiredInputCampaigns>();
        services.AddScoped<IInputCoordinationTransactionManager, InputCoordinationTransactionManager>();
        services.AddScoped<IAuditIpRetentionStore, AuditIpRetentionStore>();
        services.AddScoped<AuditIpRetentionCoordinator>();

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<IDummyHashProvider, DummyHashProvider>();
        services.AddSingleton<IJwtTokenGenerator, JwtTokenGenerator>();
        services.AddJwtAuthentication(configuration);

        services.AddScoped<UserRepository>();
        services.AddScoped<IUserRepository>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IUserQueries>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IPasswordChangeRequirementQueries>(sp => sp.GetRequiredService<UserRepository>());
        services.AddScoped<IMemberOrchardRepository, MemberOrchardRepository>();
#if !NAME_KEY_DROP
        services.AddScoped<IMemberOrchardLegacyCodes, MemberOrchardRepository>();
#endif
        services.AddScoped<IFruitTypeRepository, FruitTypeRepository>();
#if !NAME_KEY_DROP
        services.AddScoped<IFruitTypeLegacyCodes, FruitTypeRepository>();
#endif
        services.AddScoped<IFruitTypeQueries, FruitTypeQueries>();
        services.AddScoped<IInputProductRepository, InputProductRepository>();
        services.AddScoped<IInputProductQueries, InputProductQueries>();
        services.AddScoped<IInventoryItemRepository, InventoryItemRepository>();
        services.AddScoped<IInventoryItemQueries, InventoryItemQueries>();
        services.AddScoped<IUnitRepository, UnitRepository>();
        services.AddScoped<IUnitQueries, UnitQueries>();
        services.AddScoped<IVarietyRepository, VarietyRepository>();
#if !NAME_KEY_DROP
        services.AddScoped<IVarietyLegacyCodes, VarietyRepository>();
#endif
        services.AddScoped<IVarietyQueries, VarietyQueries>();
        services.AddScoped<IMemberOrchardQueries, MemberOrchardQueries>();
        services.AddScoped<IChangeHistoryRepository, ChangeHistoryRepository>();
        services.AddScoped<IZoneRepository, ZoneRepository>();
        services.AddScoped<IPlantRepository, PlantRepository>();
        services.AddScoped<ZoneRepository>();
        services.AddScoped<IZoneRepository>(sp => sp.GetRequiredService<ZoneRepository>());
#if !NAME_KEY_DROP
        services.AddScoped<IZoneLegacyCodes>(sp => sp.GetRequiredService<ZoneRepository>());
#endif
        services.AddScoped<IOrchardMapQueries>(sp => sp.GetRequiredService<ZoneRepository>());
        services.AddScoped<PlantRepository>();
        services.AddScoped<IPlantRepository>(sp => sp.GetRequiredService<PlantRepository>());
        services.AddScoped<IPlantQueries>(sp => sp.GetRequiredService<PlantRepository>());
        services.AddScoped<IPlantingRowRepository, PlantingRowRepository>();
#if !NAME_KEY_DROP
        services.AddScoped<IPlantingRowLegacyCodes, PlantingRowRepository>();
#endif
        services.AddScoped<IPlantPositionRepository, PlantPositionRepository>();
        services.AddScoped<IPlantPositionQueries, PlantPositionQueries>();
        services.AddScoped<OrchardLayoutVersionRepository>();
        services.AddScoped<IOrchardLayoutVersionRepository>(sp => sp.GetRequiredService<OrchardLayoutVersionRepository>());
        services.AddScoped<IOrchardLayoutVersionQueries>(sp => sp.GetRequiredService<OrchardLayoutVersionRepository>());
        services.AddScoped<IOrchardLayoutSnapshotService>(sp => sp.GetRequiredService<OrchardLayoutVersionRepository>());
        services.AddSingleton<IGeodeticDistanceCalculator, GeodeticDistanceCalculator>();
        services.AddScoped<IChangeHistoryRepository, ChangeHistoryRepository>();
        services.AddScoped<IOrchardQueries, OrchardQueries>();
        services.AddScoped<ISpatialTransactionManager, SpatialTransactionManager>();
        services.AddScoped<IPublicationTransactionManager, PublicationTransactionManager>();
        services.AddScoped<IStageLockTransactionManager, StageLockTransactionManager>();
        services.AddScoped<IContractTransactionManager, ContractTransactionManager>();
        services.AddScoped<IOperationalExpenseRepository, OperationalExpenseRepository>();
        services.AddScoped<IOperationalExpenseQueries, OperationalExpenseQueries>();
        services.AddScoped<IOperationalCostSummaryQueries, OperationalCostSummaryQueries>();
        services.AddScoped<IMaterialConsumptionQueries, MaterialConsumptionQueries>();
        services.AddScoped<IVarietyLifecycleRepository, VarietyLifecycleRepository>();
        services.AddScoped<IVarietyLifecycleQueries, VarietyLifecycleQueries>();
        services.AddScoped<IProtocolAdoptionRepository, ProtocolAdoptionRepository>();
        services.AddScoped<IPhiComplianceQueries, PhiComplianceQueries>();
        services.AddScoped<IPhiDecisionAudit, PhiDecisionAudit>();
        services.AddScoped<PhiAdjustmentDecisionReader>();
        services.AddScoped<IPhiEvidenceRepository, PhiEvidenceRepository>();
        services.AddScoped<HQSCare.Application.Features.PhiEvidence.IPhiEvidenceQueries, PhiEvidenceReadService>();
        services.AddScoped<IProtocolComplianceQueries, ProtocolComplianceQueries>();
        services.AddScoped<ICropSeasonRepository, CropSeasonRepository>();
        services.AddScoped<ICropSeasonCloseRepository, CropSeasonRepository>();
        services.AddScoped<ICropSeasonQueries, CropSeasonQueries>();
        services.AddScoped<IAdjustCarePlanContextLoader, AdjustCarePlanContextLoader>();
        services.AddScoped<ISeasonalCarePlanQueries, SeasonalCarePlanQueries>();
        services.AddScoped<IPasswordResetRepository, PasswordResetRepository>();
        services.AddScoped<IWorkerRepository, WorkerRepository>();
        services.AddScoped<ICareTaskRepository, CareTaskRepository>();
        services.AddScoped<ICareTaskQueries, CareTaskQueries>();
        services.AddScoped<ICareScheduleQueries, CareScheduleQueries>();
        services.AddScoped<IAttachmentRepository, AttachmentRepository>();
        services.AddScoped<IInspectionResultRepository, InspectionResultRepository>();
        services.AddScoped<IFindingRepository, FindingRepository>();
        services.AddScoped<ICareActionRepository, CareActionRepository>();
        services.AddScoped<IInspectionQueries, InspectionQueries>();
        services.AddScoped<IFindingQueries, FindingQueries>();
        services.AddScoped<IHarvestGradeRepository, HarvestGradeRepository>();
        services.AddScoped<IHarvestGradeQueries, HarvestGradeQueries>();
        services.AddScoped<IHarvestRecordRepository, HarvestRecordRepository>();
        services.AddScoped<IHarvestRecordQueries, HarvestRecordQueries>();
        services.AddScoped<IHarvestUsageQueries, HarvestUsageQueries>();
        services.AddScoped<IRevenueTransactionRepository, RevenueTransactionRepository>();
        services.AddScoped<ISeasonProductionSummaryRepository, SeasonProductionSummaryRepository>();
        services.AddScoped<IInputCampaignRepository, InputCampaignRepository>();
        services.AddScoped<ISupplierDeliveryRepository, SupplierDeliveryRepository>();
        services.AddScoped<IInputHandoverRepository, InputHandoverRepository>();
        services.AddScoped<IOutputContractRepository, OutputContractRepository>();
        services.AddScoped<IFulfillmentQueries, FulfillmentQueries>();
        services.AddScoped<IOrchardSupplyRequestRepository, OrchardSupplyRequestRepository>();
        services.AddScoped<IDeliveryLotRepository, DeliveryLotRepository>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<INotificationQueries, NotificationQueries>();
        services.AddScoped<IRecordDetailQueries, RecordDetailQueries>();
        services.AddScoped<IOrchardDashboardQueries, OrchardDashboardQueries>();
        services.AddScoped<ICooperativeDashboardQueries, CooperativeDashboardQueries>();
        services.AddScoped<CropSeasonFinancialCalculator>();
        services.AddScoped<ICropSeasonComparisonQueries, CropSeasonComparisonQueries>();
        services.AddScoped<ICropSeasonResultQueries, CropSeasonResultQueries>();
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

        services.AddDataProtection();
        HQSCare.Infrastructure.Authentication.WorkerPortalAuthenticationExtensions.AddWorkerPortalAuthentication(services, configuration);

        services.AddScoped<HQSCare.Domain.Repositories.IWorkerSecurityRepository, HQSCare.Infrastructure.Persistence.Repositories.WorkerSecurityRepository>();
        services.AddScoped<HQSCare.Application.Features.WorkerPortal.IWorkerPortalQueries, HQSCare.Infrastructure.Persistence.Repositories.WorkerPortalQueries>();
        services.AddScoped<HQSCare.Infrastructure.Persistence.Repositories.WorkerPortalTaskAndProjectionQueries>();
        services.AddScoped<HQSCare.Application.Features.WorkerPortal.Projection.IWorkerPortalTaskQueries>(
            sp => sp.GetRequiredService<HQSCare.Infrastructure.Persistence.Repositories.WorkerPortalTaskAndProjectionQueries>());
        services.AddScoped<HQSCare.Application.Features.WorkerPortal.Projection.IWorkerCompletionProjectionQueries>(
            sp => sp.GetRequiredService<HQSCare.Infrastructure.Persistence.Repositories.WorkerPortalTaskAndProjectionQueries>());
        services.AddScoped<HQSCare.Application.Common.Interfaces.IWorkerPortalDeferredEffectsBuffer, HQSCare.Infrastructure.Persistence.Services.WorkerPortalDeferredEffectsBuffer>();
        services.AddScoped<HQSCare.Infrastructure.Persistence.Services.WorkerCompletionProjectionCoordinators>();
        services.AddScoped<HQSCare.Application.Features.WorkerPortal.Projection.IWorkerCompletionPublicationCoordinator>(
            sp => sp.GetRequiredService<HQSCare.Infrastructure.Persistence.Services.WorkerCompletionProjectionCoordinators>());
        services.AddScoped<HQSCare.Application.Features.WorkerPortal.Projection.IWorkerCompletionCleanupCoordinator>(
            sp => sp.GetRequiredService<HQSCare.Infrastructure.Persistence.Services.WorkerCompletionProjectionCoordinators>());
        services.AddScoped<HQSCare.Application.Features.WorkerPortal.Projection.IWorkerCompletionStagingCoordinator>(
            sp => sp.GetRequiredService<HQSCare.Infrastructure.Persistence.Services.WorkerCompletionProjectionCoordinators>());
        services.AddScoped<HQSCare.Application.Common.Interfaces.IWorkerPortalTransactionFactory, HQSCare.Infrastructure.Persistence.Services.WorkerPortalTransactionFactory>();
        services.AddScoped<HQSCare.Infrastructure.Persistence.Services.WorkerPortalLockCoordinator>();
        services.AddScoped<HQSCare.Application.Common.Interfaces.IWorkerPortalCoordinator, HQSCare.Infrastructure.Persistence.Services.WorkerPortalCoordinator>();

        services.AddSingleton<HQSCare.Application.Common.Interfaces.IWorkerInvitationProtector, HQSCare.Infrastructure.Security.WorkerInvitationProtector>();
        services.AddSingleton<HQSCare.Infrastructure.Security.WorkerTokenService>();
        services.AddSingleton<HQSCare.Application.Common.Interfaces.IWorkerTokenIssuer>(
            sp => sp.GetRequiredService<HQSCare.Infrastructure.Security.WorkerTokenService>());
        services.AddSingleton<HQSCare.Application.Common.Interfaces.IWorkerPortalRateLimiter, HQSCare.Infrastructure.Security.RedisWorkerPortalRateLimiter>();

        services.AddScoped<HQSCare.Application.Common.Interfaces.IWorkerPiiRetentionStore, HQSCare.Infrastructure.Persistence.Repositories.WorkerPiiRetentionStore>();
        services.AddScoped<HQSCare.Infrastructure.Services.WorkerPiiRetentionCoordinator>();
        services.AddScoped<HQSCare.Infrastructure.Services.WorkerRestoreFenceCoordinator>();

        services.AddOptions<DecoderWorkerOptions>()
            .Bind(configuration.GetSection(DecoderWorkerOptions.SectionName))
            .PostConfigure(opt =>
            {
                opt.MaxConcurrentWorkers = Math.Clamp(opt.MaxConcurrentWorkers, 1, 5);
                opt.MaxQueueLength = Math.Clamp(opt.MaxQueueLength, 1, 10);
                if (opt.HardTimeout <= TimeSpan.Zero || opt.HardTimeout > TimeSpan.FromSeconds(2.0))
                {
                    opt.HardTimeout = TimeSpan.FromSeconds(2.0);
                }

                if (opt.ExitReaperTimeout <= TimeSpan.Zero || opt.ExitReaperTimeout > TimeSpan.FromMilliseconds(500))
                {
                    opt.ExitReaperTimeout = TimeSpan.FromMilliseconds(500);
                }

                if (opt.QueueTimeout <= TimeSpan.Zero || opt.QueueTimeout > TimeSpan.FromSeconds(1.0))
                {
                    opt.QueueTimeout = TimeSpan.FromSeconds(1.0);
                }
            });

        services.AddSingleton<IProcessLauncher, DefaultProcessLauncher>();
        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<IJobObjectService, WindowsJobObjectService>();
        }
        else
        {
            services.AddSingleton<IJobObjectService, PosixProcessContainmentService>();
        }

        services.AddSingleton<IWorkerTransportFactory, DefaultWorkerTransportFactory>();
        services.AddSingleton<DecoderWorkerPool>();
        services.AddSingleton<IImageValidator, OutOfProcessImageValidator>();
        services.AddSingleton<IIngressUploadConcurrencyGate, IngressUploadConcurrencyGate>();

        services.Configure<PhotoStorageOptions>(configuration.GetSection(PhotoStorageOptions.SectionName));
        services.Configure<AzureBlobStorageOptions>(configuration.GetSection(AzureBlobStorageOptions.SectionName));
        services.Configure<AzureStorageTelemetryOptions>(configuration.GetSection(AzureStorageTelemetryOptions.SectionName));
        services.TryAddSingleton(_ => new ArmClient(new DefaultAzureCredential()));
        services.AddSingleton<AzureStorageTelemetryService>();
        services.AddSingleton(sp => new AzureBlobStorage(sp.GetRequiredService<IOptions<AzureBlobStorageOptions>>()));
        services.AddScoped<ITaskPhotoUploadLeaseService, TaskPhotoUploadLeaseService>();
        services.AddScoped<IFindingPhotoUploadLeaseService, FindingPhotoUploadLeaseService>();

        // Environment gate: LocalFileStorage is registered only in Development and Testing environments (ADR-018, SF-04)
        // when Azure Blob Storage URI/container is not explicitly configured.
        // Production fail-closed: In production, no fallback to LocalFileStorage is permitted.
        var azureBlobUri = configuration[$"{AzureBlobStorageOptions.SectionName}:ServiceUri"];
        var azureBlobContainer = configuration[$"{AzureBlobStorageOptions.SectionName}:ContainerName"];
        if (!string.IsNullOrWhiteSpace(azureBlobUri) && !string.IsNullOrWhiteSpace(azureBlobContainer))
        {
            services.AddSingleton<IFileStorage>(sp => sp.GetRequiredService<AzureBlobStorage>());
        }
        else if (environment is not null && (environment.IsDevelopment() || environment.IsEnvironment("Testing")))
        {
            services.Configure<LocalFileStorageOptions>(options =>
            {
                configuration.GetSection(LocalFileStorageOptions.SectionName).Bind(options);

                var webHostEnv = environment as Microsoft.AspNetCore.Hosting.IWebHostEnvironment;
                var hostWebRoot = webHostEnv?.WebRootPath;
                if (string.IsNullOrWhiteSpace(hostWebRoot) && !string.IsNullOrWhiteSpace(environment.ContentRootPath))
                {
                    hostWebRoot = Path.Combine(environment.ContentRootPath, "wwwroot");
                }

                if (!string.IsNullOrWhiteSpace(hostWebRoot))
                {
                    options.WebRootPath = hostWebRoot;
                }
            });
            services.AddSingleton<IFileStorage, LocalFileStorage>();
        }

        services.AddScoped<WorkerPhotoUploadAndCompleteCoordinators>();
        services.AddScoped<IWorkerPhotoUploadCoordinator>(
            sp => sp.GetRequiredService<WorkerPhotoUploadAndCompleteCoordinators>());
        services.AddScoped<IWorkerTaskCompletionCoordinator>(
            sp => sp.GetRequiredService<WorkerPhotoUploadAndCompleteCoordinators>());
        services.AddScoped<IWorkerPhotoReadAuthorizer>(
            sp => sp.GetRequiredService<WorkerPhotoUploadAndCompleteCoordinators>());

        services.AddScoped<ISmtpEmailSender, SmtpEmailSender>();
        services.AddScoped<IAccessResetTokenService, RedisAccessResetTokenService>();
        services.AddScoped<IAccessResetMail, AccessResetMail>();
        services.AddScoped<ICampaignPublicationEmailDelivery, CampaignPublicationEmailDelivery>();
        services.AddSingleton<CampaignPublicationEmailWorker>();
        services.AddSingleton<ICampaignPublicationEmails>(sp => sp.GetRequiredService<CampaignPublicationEmailWorker>());
        services.AddScoped<ISeasonalCarePlanAdjustmentCoordinationLock, RedisSeasonalCarePlanAdjustmentCoordinationLock>();
        services.AddScoped<ISeasonalCarePlanAdjustmentCycleExecutor, SeasonalCarePlanAdjustmentCycleExecutor>();

        services.Configure<ReminderJobsOptions>(configuration.GetSection(ReminderJobsOptions.SectionName));
        services.AddSingleton<IValidateOptions<ReminderJobsOptions>, ReminderJobsOptionsValidator>();
        services.AddOptions<ReminderJobsOptions>().ValidateOnStart();

        services.AddScoped<ICareDueReminderStore, EfCareDueReminderStore>();
        services.AddScoped<IStageReviewReminderStore, EfStageReviewReminderStore>();
        services.AddScoped<ICareDueReminderCycleExecutor, CareDueReminderCycleExecutor>();
        services.AddScoped<IStageReviewReminderCycleExecutor, StageReviewReminderCycleExecutor>();
        services.AddScoped<IMandatoryProtocolComplianceCycleExecutor, MandatoryProtocolComplianceCycleExecutor>();

        services.AddSingleton<ICareDueReminderCoordinationLock, RedisCareDueReminderCoordinationLock>();
        services.AddSingleton<IStageReviewReminderCoordinationLock, RedisStageReviewReminderCoordinationLock>();
        services.AddSingleton<IFe02DeadlineReminderCoordinationLock, RedisFe02DeadlineReminderCoordinationLock>();
        services.AddScoped<Fe02DeadlineReminderCycleExecutor>();
        services.AddSingleton<IMandatoryProtocolComplianceCoordinationLock, RedisMandatoryProtocolComplianceCoordinationLock>();

        // The generator builds the API host for metadata only; workers can write to external stores.
        if (!isDocumentGenerationRun)
        {
            services.AddHostedService<HQSCare.Infrastructure.Storage.StagedUploadMaintenanceWorker>();
            services.AddHostedService<Fe02NotificationWorker>();
            services.AddHostedService<SecurityOperationReconciliationWorker>();
            services.AddHostedService<AuditIpRetentionWorker>();
            services.AddHostedService<WorkerPiiRetentionWorker>();
            services.AddHostedService<PasswordResetDeliveryWorker>();
            services.AddHostedService<InputCampaignClosureWorker>();
            services.AddHostedService(sp => sp.GetRequiredService<CampaignPublicationEmailWorker>());
            services.AddHostedService<SeasonalCarePlanEffectiveAdjustmentProcessor>();
            services.AddHostedService<CareDueReminderJob>();
            services.AddHostedService<StageReviewReminderJob>();
            services.AddHostedService<Fe02DeadlineReminderJob>();
            services.AddHostedService<MonitorMandatoryProtocolDeadlinesJob>();
        }

        return services;
    }

    private sealed class ScopedApplicationDbContextFactory(DbContextOptions<ApplicationDbContext> options)
        : IDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext() => new(options);

        public Task<ApplicationDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(CreateDbContext());
        }
    }
}

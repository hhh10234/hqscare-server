using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Persistence.Repositories;
using HQSCare.Infrastructure.Security;
using HQSCare.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure;

public static partial class DependencyInjection
{
    private static void AddEmailDelivery(IServiceCollection services)
    {
        services.AddScoped<ISmtpEmailSender, SmtpEmailSender>();
        services.AddScoped<IAccessResetTokenService, RedisAccessResetTokenService>();
        services.AddScoped<IAccessResetMail, AccessResetMail>();
        services.AddScoped<ICampaignPublicationEmailDelivery, CampaignPublicationEmailDelivery>();
        services.AddSingleton<CampaignPublicationEmailWorker>();
        services.AddSingleton<ICampaignPublicationEmails>(sp => sp.GetRequiredService<CampaignPublicationEmailWorker>());
    }

    private static void AddReminderServices(IServiceCollection services, IConfiguration configuration)
    {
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
        services.AddSingleton<ISupplyDeadlineReminderCoordinationLock, RedisSupplyDeadlineReminderCoordinationLock>();
        services.AddScoped<SupplyDeadlineReminderCycleExecutor>();
        services.AddSingleton<IMandatoryProtocolComplianceCoordinationLock, RedisMandatoryProtocolComplianceCoordinationLock>();
    }

    private static void AddHostedJobs(IServiceCollection services, bool isDocumentGenerationRun)
    {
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
            services.AddHostedService<SupplyDeadlineReminderJob>();
            services.AddHostedService<MonitorMandatoryProtocolDeadlinesJob>();
            services.AddHostedService<StorageTelemetryWriter>();
        }
    }
}

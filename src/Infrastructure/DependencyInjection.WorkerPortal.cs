using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HQSCare.Infrastructure;

public static partial class DependencyInjection
{
    private static void AddWorkerPortal(IServiceCollection services, IConfiguration configuration)
    {
        services.AddDataProtection();
        HQSCare.Infrastructure.Authentication.WorkerPortalAuthenticationExtensions.AddWorkerPortalAuthentication(services, configuration);

        services.AddScoped<HQSCare.Domain.Repositories.IWorkerSecurityRepository, HQSCare.Infrastructure.Persistence.Repositories.WorkerSecurityRepository>();
        services.AddScoped<HQSCare.Application.Features.WorkerPortal.IWorkerPortalQueries, HQSCare.Infrastructure.Persistence.Repositories.WorkerPortalQueries>();
        services.AddScoped<HQSCare.Infrastructure.Persistence.Repositories.WorkerPortalTaskAndProjectionQueries>();
        services.AddScoped<HQSCare.Application.Features.WorkerPortal.IWorkerPortalTaskQueries>(
            sp => sp.GetRequiredService<HQSCare.Infrastructure.Persistence.Repositories.WorkerPortalTaskAndProjectionQueries>());
        services.AddScoped<HQSCare.Application.Features.WorkerPortal.IWorkerCompletionProjectionQueries>(
            sp => sp.GetRequiredService<HQSCare.Infrastructure.Persistence.Repositories.WorkerPortalTaskAndProjectionQueries>());
        services.AddScoped<HQSCare.Application.Common.Interfaces.IWorkerPortalDeferredEffectsBuffer, HQSCare.Infrastructure.Persistence.Services.WorkerPortalDeferredEffectsBuffer>();
        services.AddScoped<HQSCare.Infrastructure.Persistence.Services.WorkerCompletionProjectionCoordinators>();
        services.AddScoped<HQSCare.Application.Features.WorkerPortal.IWorkerCompletionPublicationCoordinator>(
            sp => sp.GetRequiredService<HQSCare.Infrastructure.Persistence.Services.WorkerCompletionProjectionCoordinators>());
        services.AddScoped<HQSCare.Application.Features.WorkerPortal.IWorkerCompletionCleanupCoordinator>(
            sp => sp.GetRequiredService<HQSCare.Infrastructure.Persistence.Services.WorkerCompletionProjectionCoordinators>());
        services.AddScoped<HQSCare.Application.Features.WorkerPortal.IWorkerCompletionStagingCoordinator>(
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
    }

    private static void AddWorkerPhotoCoordinators(IServiceCollection services)
    {
        services.AddScoped<WorkerPhotoUploadAndCompleteCoordinators>();
        services.AddScoped<IWorkerPhotoUploadCoordinator>(
            sp => sp.GetRequiredService<WorkerPhotoUploadAndCompleteCoordinators>());
        services.AddScoped<IWorkerReworkProjection>(
            sp => sp.GetRequiredService<WorkerPhotoUploadAndCompleteCoordinators>());
        services.AddScoped<IWorkerTaskCompletionCoordinator>(
            sp => sp.GetRequiredService<WorkerPhotoUploadAndCompleteCoordinators>());
        services.AddScoped<IWorkerPhotoReadAuthorizer>(
            sp => sp.GetRequiredService<WorkerPhotoUploadAndCompleteCoordinators>());
    }
}

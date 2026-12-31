using HQSCare.Infrastructure.Persistence;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

#if !NAME_KEY_DROP
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Features.Varieties;
using HQSCare.Infrastructure.Persistence.Repositories;
#endif

namespace HQSCare.Infrastructure;

public static partial class DependencyInjection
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
        AddStagedContractUploads(services);
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new OrchardProtocolRollout(
            configuration.GetValue<bool?>("VietGap:UseOrchardScopes") ?? environment?.IsDevelopment() == true));
        AddContractFileStorage(services);
        AddRequestIdentity(services);
        AddDatabase(services);
        AddCoordinationPersistence(services);
        AddAccountAuthentication(services, configuration);
        AddCatalogAndOrchardPersistence(services);
        AddSeasonAndOperationalPersistence(services);
        services.AddScoped<ApplicationDbContextInitialiser>();
        AddRedisAndAccountSecurity(services, configuration, environment);
        AddWorkerPortal(services, configuration);
        AddImageDecoder(services, configuration);
        AddPhotoStorage(services, configuration, environment);
        AddWorkerPhotoCoordinators(services);
        AddEmailDelivery(services);
        AddReminderServices(services, configuration);
        AddHostedJobs(services, isDocumentGenerationRun);

        return services;
    }
}

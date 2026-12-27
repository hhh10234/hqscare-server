using System.Reflection;
using FluentValidation;
using HQSCare.Application.Common.Behaviours;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Common.Options;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Users.Common;
using HQSCare.Domain.Common;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using HQSCare.Application.Features.CareTasks.Common;
using HQSCare.Application.Features.Commitments.Common;
using HQSCare.Application.Features.CropSeasons.Common;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Application.Features.InventoryItems.Common;
using HQSCare.Application.Features.VarietyLifecycles.Common;

namespace HQSCare.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(AssemblyMarker).Assembly;

        services.AddOptions<AutoMapperLicenseOptions>();
        services.AddAutoMapper(
            (serviceProvider, cfg) => cfg.LicenseKey =
                serviceProvider.GetRequiredService<IOptions<AutoMapperLicenseOptions>>().Value.LicenseKey,
            assembly);
        services.AddScoped<RoutineCareTaskScheduling>();
        services.AddScoped<PendingCareTaskMaterializer>();
        services.AddScoped<LocalInventoryItemCreation>();
        services.AddScoped<ScopedProtocolPublication>();
        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);

        services.AddSingleton<IValidateOptions<RequestLoggingOptions>, RequestLoggingOptionsValidator>();
        services.AddOptions<RequestLoggingOptions>().ValidateOnStart();

        services.AddSingleton<IValidateOptions<TokenOptions>, TokenOptionsValidator>();
        services.AddOptions<TokenOptions>().ValidateOnStart();

        services.AddScoped<CommitmentMutationGuard>();
        services.AddScoped<HQSCare.Application.Features.OfferResponses.OfferNotifier>();
        services.AddScoped<ISecurityLogCollector, SecurityLogCollector>();
        services.AddScoped<InputCoordinationOperationContext>();
        services.AddScoped<IProductUnitCatalog, ProductUnitCatalog>();
        services.AddScoped<CareTaskPhotoCompletionContext>();
        services.AddScoped<ISecurityOperationCoordinator, SecurityOperationCoordinator>();

        services.AddScoped<PhiScheduleEvidence>();
        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(UnhandledExceptionBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(LoggingBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(PerformanceBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(ValidationBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(SpatialTransactionBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(PublicationTransactionBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(InputCoordinationTransactionBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(ContractTransactionBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(PhiSeasonTransactionBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(CoordinationDocumentUploadBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(ProductUnitTransactionBehaviour<,>));
            cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(UnitOfWorkBehaviour<,>));
        });

        RegisterResultFailureFactories(services, assembly);

        return services;
    }

    private static void RegisterResultFailureFactories(IServiceCollection services, Assembly assembly)
    {
        services.TryAddTransient<IResultFailureFactory<Result>, ResultFailureFactory>();

        // Automatically discover and register failure factories for all Result<TValue> response types in the assembly
        var requestInterfaceType = typeof(IRequest<>);

        var responseTypes = assembly.GetTypes()
            .Where(t => !t.IsAbstract && !t.IsInterface)
            .SelectMany(t => t.GetInterfaces())
            .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == requestInterfaceType)
            .Select(i => i.GetGenericArguments()[0])
            .Distinct();

        foreach (var responseType in responseTypes)
        {
            if (responseType == typeof(Result))
            {
                continue;
            }

            if (responseType.IsGenericType && responseType.GetGenericTypeDefinition() == typeof(Result<>))
            {
                var valueType = responseType.GetGenericArguments()[0];
                var serviceType = typeof(IResultFailureFactory<>).MakeGenericType(responseType);
                var implementationType = typeof(TypedResultFailureFactory<>).MakeGenericType(valueType);

                services.TryAddTransient(serviceType, implementationType);
            }
        }
    }
}

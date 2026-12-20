using System.Reflection;
using FluentValidation;
using HQSCare.Application.Common.Behaviours;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CareTasks;
using HQSCare.Application.Features.CareTasks.Commands.CompleteCareTask;
using HQSCare.Application.Features.InputCoordination;
using HQSCare.Application.Features.Users.Services;
using HQSCare.Domain.Common;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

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
        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);

        services.AddSingleton<IValidateOptions<RequestLoggingOptions>, RequestLoggingOptionsValidator>();
        services.AddOptions<RequestLoggingOptions>().ValidateOnStart();

        services.AddSingleton<IValidateOptions<TokenOptions>, TokenOptionsValidator>();
        services.AddOptions<TokenOptions>().ValidateOnStart();

        services.AddScoped<HQSCare.Application.Features.Commitments.CommitmentMutationGuard>();
        services.AddScoped<HQSCare.Application.Features.OfferResponses.OfferNotifier>();
        services.AddScoped<ISecurityLogCollector, SecurityLogCollector>();
        services.AddScoped<InputCoordinationCommandService>();
        services.AddScoped<InputCoordinationOperationContext>();
        services.AddScoped<CareTaskPhotoCompletionContext>();
        services.AddScoped<ISecurityOperationCoordinator, SecurityOperationCoordinator>();

        services.AddScoped<Features.CropSeasons.PhiScheduleEvidence>();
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

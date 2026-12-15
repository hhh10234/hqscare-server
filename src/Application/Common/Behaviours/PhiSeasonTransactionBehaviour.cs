using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Common.Behaviours;

internal sealed class PhiSeasonTransactionBehaviour<TRequest, TResponse>(
    IPublicationTransactionManager transactionManager,
    IInspectionMutationContext inspections,
    ISeasonProductionSummaryQueries seasons,
    ICropSeasonRepository cropSeasons,
    ICurrentUser actor,
    IResultFailureFactory<TResponse> failureFactory)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : Result
{
    public async Task<TResponse> Handle(
        TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (request is IProtocolProductMutationCommand protocol)
        {
            var ids = protocol.Stages?.SelectMany(stage => stage.SeasonalStages ?? [])
                .SelectMany(stage => stage.CareActions ?? [])
                .Where(action => action.DefaultInputProductId.HasValue)
                .Select(action => action.DefaultInputProductId!.Value)
                .Distinct().ToArray() ?? [];
            if (ids.Length == 0)
            {
                return await next();
            }

            await using var productScope = await transactionManager.BeginProtocolProductsScopeAsync(ids, cancellationToken);
            return await CompleteAsync(productScope, next, cancellationToken);
        }

        Guid seasonId;
        if (request is IDeliveryLotSeasonMutationCommand lotMutation)
        {
            var season = await inspections.ResolveCropSeasonAsync(lotMutation.DeliveryLotId, cancellationToken);
            if (!season.HasValue)
            {
                return failureFactory.Create(DeliveryLotErrors.NotFound(lotMutation.DeliveryLotId));
            }

            seasonId = season.Value;
        }
        else if (request is IPhiExceptionMutationCommand exception)
        {
            var season = await cropSeasons.GetSeasonIdByAdjustmentIdAsync(exception.AdjustmentId, cancellationToken);
            if (!season.HasValue)
            {
                return failureFactory.Create(VarietyLifecycleErrors.ExceptionAdjustmentNotFound(exception.AdjustmentId));
            }

            seasonId = season.Value;
        }
        else if (request is IPhiSeasonMutationCommand mutation)
        {
            seasonId = mutation.CropSeasonId;
            if (await seasons.GetOrchardOwnerIdByCropSeasonAsync(seasonId, cancellationToken) != actor.Id)
            {
                return failureFactory.Create(request is IDeliveryMutationCommand
                    ? DeliveryLotErrors.NotFound(Guid.Empty)
                    : CropSeasonErrors.NotFound(seasonId));
            }
        }
        else
        {
            return await next();
        }

        // The outer contract transaction, when present, commits the lot and releases both locks.
        await using var scope = await transactionManager.BeginPhiScopeAsync(seasonId, cancellationToken);
        return await CompleteAsync(scope, next, cancellationToken);
    }

    private static async Task<TResponse> CompleteAsync(
        IPublicationTransactionScope scope, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        try
        {
            var response = await next();
            if (response.IsSuccess)
            {
                await scope.CommitAsync(cancellationToken);
            }
            else
            {
                await scope.RollbackAsync(CancellationToken.None);
            }

            return response;
        }
        catch
        {
            await scope.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}

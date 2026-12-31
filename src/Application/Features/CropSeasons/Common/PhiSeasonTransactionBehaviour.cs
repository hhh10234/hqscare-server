using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Commands.AdjustCarePlan;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Application.Features.DeliveryLots.Commands.DecideDeliveryHold;
using HQSCare.Application.Features.SeasonProductionSummaries;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Application.Features.VarietyLifecycles.Commands.AcknowledgeProtocolAdoption;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Commands.DeleteVarietyLifecycleDraft;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.CropSeasons.Commands.ApplySeasonalCarePlan;
using HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;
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
            await using var productScope = await transactionManager.BeginProtocolProductsScopeAsync(ids, cancellationToken);
            if (request is CreateVarietyLifecycleCommand createProtocol)
            {
                await transactionManager.LockProtocolVarietyAsync(createProtocol.VarietyId, null, cancellationToken);
            }
            else if (request is UpdateVarietyLifecycleCommand updateProtocol)
            {
                await transactionManager.LockProtocolVarietyAsync(null, updateProtocol.Id, cancellationToken);
            }

            return await CompleteAsync(productScope, next, cancellationToken);
        }

        if (request is CreateCropSeasonCommand createSeason)
        {
            await using var createScope = await transactionManager.BeginProtocolProductsScopeAsync([], cancellationToken);
            await transactionManager.LockProtocolVarietyAsync(createSeason.VarietyId, null, cancellationToken);
            return await CompleteAsync(createScope, next, cancellationToken);
        }

        if (request is ExtendProtocolCommand grant)
        {
            await using var grantScope = await transactionManager.BeginProtocolProductsScopeAsync([], cancellationToken);
            await transactionManager.LockProtocolVarietyAsync(null, grant.LifecycleId, cancellationToken);
            return await CompleteAsync(grantScope, next, cancellationToken);
        }

        if (request is AcknowledgeProtocolAdoptionCommand acknowledge)
        {
            await using var acknowledgeScope = await transactionManager.BeginProtocolProductsScopeAsync([], cancellationToken);
            await transactionManager.LockProtocolVarietyAsync(null, acknowledge.VarietyLifecycleId, cancellationToken);
            return await CompleteAsync(acknowledgeScope, next, cancellationToken);
        }

        if (request is DeleteVarietyLifecycleDraftCommand deleteProtocol)
        {
            await using var deleteScope = await transactionManager.BeginProtocolProductsScopeAsync([], cancellationToken);
            await transactionManager.LockProtocolVarietyAsync(null, deleteProtocol.Id, cancellationToken);
            return await CompleteAsync(deleteScope, next, cancellationToken);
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
        else if (request is ApplySeasonalCarePlanCommand apply)
        {
            seasonId = apply.CropSeasonId;
            if (!SeasonAuthority.CanManage(actor))
            {
                return failureFactory.Create(CropSeasonErrors.NotFound(seasonId));
            }
        }
        else if (request is DecideDeliveryHoldCommand hold)
        {
            // Cooperative decisions and owner deliveries must serialize on the same season.
            seasonId = hold.CropSeasonId;
        }
        else if (request is IPhiSeasonMutationCommand mutation)
        {
            seasonId = mutation.CropSeasonId;
            if (request is AdjustCarePlanCommand ? !SeasonAuthority.CanManage(actor)
                : await seasons.GetOrchardOwnerIdByCropSeasonAsync(seasonId, cancellationToken) != actor.Id)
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
        await using var scope = request is ApplySeasonalCarePlanCommand
            ? await transactionManager.BeginCarePlanScopeAsync(seasonId, cancellationToken)
            : await transactionManager.BeginPhiScopeAsync(seasonId, cancellationToken);
        if (request is ApplySeasonalCarePlanCommand)
        {
            var season = await cropSeasons.GetByIdAsync(seasonId, cancellationToken);
            await transactionManager.LockProtocolVarietyAsync(season?.VarietyId, null, cancellationToken);
        }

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

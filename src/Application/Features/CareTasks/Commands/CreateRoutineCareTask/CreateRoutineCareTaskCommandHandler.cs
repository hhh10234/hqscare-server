using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.CareTasks.Common;
using HQSCare.Application.Features.CropSeasons.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.CreateRoutineCareTask;

internal sealed class CreateRoutineCareTaskCommandHandler(
    ICareTaskRepository careTaskRepository,
    ICropSeasonRepository cropSeasonRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IPlantRepository plantRepository,
    IInventoryItemRepository inventoryItemRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IStageLockTransactionManager stageLockTransactionManager,
    PhiScheduleEvidence? phiEvidence = null,
    IPhiDecisionAudit? phiAudit = null)
    : IRequestHandler<CreateRoutineCareTaskCommand, Result<CreateCareTaskResponse>>
{
    public async Task<Result<CreateCareTaskResponse>> Handle(
        CreateRoutineCareTaskCommand request,
        CancellationToken cancellationToken)
    {
        var initialSeason = await cropSeasonRepository.GetWithZoneByIdAsNoTrackingAsync(request.CropSeasonId, cancellationToken);
        if (initialSeason is null || initialSeason.Zone is null)
        {
            return Result.Failure<CreateCareTaskResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        var memberOrchard = await memberOrchardRepository.GetByIdAsync(initialSeason.Zone.MemberOrchardId, cancellationToken);
        if (memberOrchard is null || memberOrchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CreateCareTaskResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        var stageLock = await stageLockTransactionManager.BeginStageAndSeasonLockAsync(
            request.CropSeasonStageId, request.CropSeasonId, cancellationToken);
        try
        {
            var result = await ExecuteLockedAsync(request, memberOrchard, cancellationToken);
            if (result.IsFailure)
            {
                await stageLock.RollbackAsync(CancellationToken.None);
                await stageLock.DisposeAsync();
            }

            return result;
        }
        catch
        {
            await stageLock.RollbackAsync(CancellationToken.None);
            await stageLock.DisposeAsync();
            throw;
        }
    }

    private async Task<Result<CreateCareTaskResponse>> ExecuteLockedAsync(
        CreateRoutineCareTaskCommand request,
        MemberOrchard memberOrchard,
        CancellationToken cancellationToken)
    {
        var season = await cropSeasonRepository.GetForRoutineCareTaskAsync(
            request.CropSeasonId, request.CropSeasonStageId, request.ExpectedCareId, cancellationToken);
        if (season is null || season.Zone is null)
        {
            return Result.Failure<CreateCareTaskResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        if (season.Zone.MemberOrchardId != memberOrchard.Id
            || (season.Zone.MemberOrchard?.OwnerId ?? memberOrchard.OwnerId) != currentUser.Id)
        {
            return Result.Failure<CreateCareTaskResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        if (season.Status != CropSeasonStatus.Active)
        {
            return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.CropSeasonNotActive);
        }

        var stage = season.Stages.FirstOrDefault(s => s.Id == request.CropSeasonStageId);
        if (stage is null)
        {
            return Result.Failure<CreateCareTaskResponse>(CropSeasonErrors.StageNotFound);
        }

        if (stage.Status != CropSeasonStageStatus.Active)
        {
            return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.CrossOrchardTarget);
        }

        ExpectedCare? expectedCare = null;
        if (request.ExpectedCareId.HasValue)
        {
            expectedCare = stage.ExpectedCares.FirstOrDefault(ec => ec.Id == request.ExpectedCareId.Value);
            if (expectedCare is null)
            {
                var inOtherStage = season.Stages.SelectMany(s => s.ExpectedCares).Any(ec => ec.Id == request.ExpectedCareId.Value);
                if (inOtherStage)
                {
                    return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.CrossOrchardTarget);
                }

                return Result.Failure<CreateCareTaskResponse>(CropSeasonErrors.CareActionNotFound);
            }
        }

        if (expectedCare is not null && await careTaskRepository.HasPlanGeneratedTaskForOccurrenceAsync(
            expectedCare.Id, expectedCare.OccurrenceNumber, includeCancelled: false, cancellationToken))
        {
            return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.ExpectedCareTaskAlreadyExists);
        }

        var scheduling = new RoutineCareTaskScheduling(careTaskRepository, zoneRepository, plantingRowRepository,
            plantRepository, inventoryItemRepository, changeHistoryRepository, currentUser, timeProvider,
            clientIpProvider, phiEvidence, phiAudit);
        return await scheduling.ScheduleAsync(request, memberOrchard, season, stage, expectedCare, null, cancellationToken);
    }
}

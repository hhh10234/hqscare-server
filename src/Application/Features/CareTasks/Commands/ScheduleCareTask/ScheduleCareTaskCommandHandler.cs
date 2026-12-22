using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.CareTasks.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.ScheduleCareTask;

internal sealed class ScheduleCareTaskCommandHandler(
    ICareTaskRepository careTaskRepository,
    ICropSeasonRepository cropSeasonRepository,
    IMemberOrchardRepository memberOrchardRepository,
    ICurrentUser currentUser,
    IStageLockTransactionManager stageLockTransactionManager,
    RoutineCareTaskScheduling scheduling)
    : IRequestHandler<ScheduleCareTaskCommand, Result<CreateCareTaskResponse>>
{
    public async Task<Result<CreateCareTaskResponse>> Handle(ScheduleCareTaskCommand request, CancellationToken ct)
    {
        var initialTask = await careTaskRepository.GetByIdAsNoTrackingAsync(request.Id, ct);
        if (initialTask is null)
        {
            return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.NotFound(request.Id));
        }

        var orchard = await memberOrchardRepository.GetByIdAsNoTrackingAsync(initialTask.MemberOrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.NotFound(request.Id));
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersion) || !initialTask.RowVersion.SequenceEqual(rowVersion))
        {
            return Result.Failure<CreateCareTaskResponse>(CommonErrors.ConcurrencyConflict);
        }

        if (initialTask.Status != CareTaskStatus.PendingScheduling || initialTask.CropSeasonStageId is not { } stageId
            || initialTask.CropSeasonId is not { } seasonId || initialTask.ExpectedCareId is not { } expectedCareId)
        {
            return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.InvalidStatusTransition);
        }

        var stageLock = await stageLockTransactionManager.BeginStageAndSeasonLockAsync(stageId, seasonId, ct);
        try
        {
            var result = await ScheduleLockedAsync(request, rowVersion, orchard, seasonId, stageId, expectedCareId, ct);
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

    private async Task<Result<CreateCareTaskResponse>> ScheduleLockedAsync(
        ScheduleCareTaskCommand request, byte[] rowVersion, MemberOrchard orchard,
        Guid seasonId, Guid stageId, Guid expectedCareId, CancellationToken ct)
    {
        var task = await careTaskRepository.GetForUpdateAsync(request.Id, rowVersion, ct);
        if (task is null || task.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.NotFound(request.Id));
        }

        if (!task.RowVersion.SequenceEqual(rowVersion))
        {
            return Result.Failure<CreateCareTaskResponse>(CommonErrors.ConcurrencyConflict);
        }

        var season = await cropSeasonRepository.GetForRoutineCareTaskAsync(seasonId, stageId, expectedCareId, ct);
        if (season?.Zone?.MemberOrchard is null || season.Zone.MemberOrchardId != orchard.Id
            || season.Zone.MemberOrchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.NotFound(request.Id));
        }

        var stage = season.Stages.FirstOrDefault(candidate => candidate.Id == stageId);
        var expectedCare = stage?.ExpectedCares.FirstOrDefault(candidate => candidate.Id == expectedCareId);
        if (stage is null || expectedCare is null || !task.CanSchedule(season, stage, expectedCare))
        {
            return Result.Failure<CreateCareTaskResponse>(CareTaskErrors.InvalidStatusTransition);
        }

        return await scheduling.ScheduleAsync(request, orchard, season, stage, expectedCare, task, ct);
    }
}

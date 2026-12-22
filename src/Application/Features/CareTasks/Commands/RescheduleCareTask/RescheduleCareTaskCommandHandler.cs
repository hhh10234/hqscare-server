using System.Globalization;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Common;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Commands.RescheduleCareTask;

internal sealed class RescheduleCareTaskCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    ICropSeasonRepository cropSeasonRepository,
    IStageLockTransactionManager stageLocks,
    RoutineCareTaskScheduling scheduling)
    : IRequestHandler<RescheduleCareTaskCommand, Result<RescheduleCareTaskResponse>>
{
    public async Task<Result<RescheduleCareTaskResponse>> Handle(
        RescheduleCareTaskCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<RescheduleCareTaskResponse>(CommonErrors.ConcurrencyConflict);
        }

        var task = await careTaskRepository.GetByIdAsNoTrackingAsync(request.Id, cancellationToken);
        if (task is null)
        {
            return Result.Failure<RescheduleCareTaskResponse>(CareTaskErrors.NotFound(request.Id));
        }

        var orchard = await memberOrchardRepository.GetByIdAsNoTrackingAsync(task.MemberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<RescheduleCareTaskResponse>(CareTaskErrors.NotFound(request.Id));
        }

        if (!task.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<RescheduleCareTaskResponse>(CommonErrors.ConcurrencyConflict);
        }

        if (task.TaskType != CareTaskType.RoutineCare || task.ExpectedCareId is null
            || task.CropSeasonId is not { } seasonId || task.CropSeasonStageId is not { } stageId)
        {
            return await ExecuteAsync(request, originalRowVersion, orchard.Id, null, null, cancellationToken);
        }

        var scope = await stageLocks.BeginStageAndSeasonLockAsync(stageId, seasonId, cancellationToken);
        try
        {
            var result = await ExecuteAsync(request, originalRowVersion, orchard.Id, seasonId, stageId, cancellationToken);
            if (result.IsFailure)
            {
                await scope.RollbackAsync(CancellationToken.None);
                await scope.DisposeAsync();
            }

            return result;
        }
        catch
        {
            await scope.RollbackAsync(CancellationToken.None);
            await scope.DisposeAsync();
            throw;
        }
    }

    private async Task<Result<RescheduleCareTaskResponse>> ExecuteAsync(
        RescheduleCareTaskCommand request, byte[] rowVersion, Guid orchardId, Guid? seasonId, Guid? stageId,
        CancellationToken cancellationToken)
    {
        var task = await careTaskRepository.GetForUpdateAsync(request.Id, rowVersion, cancellationToken);
        if (task is null || task.MemberOrchardId != orchardId)
        {
            return Result.Failure<RescheduleCareTaskResponse>(CareTaskErrors.NotFound(request.Id));
        }

        if (!task.RowVersion.SequenceEqual(rowVersion))
        {
            return Result.Failure<RescheduleCareTaskResponse>(CommonErrors.ConcurrencyConflict);
        }

        var previousExecutionDate = task.ExecutionDate;
        var todayInVietnam = timeProvider.GetVietnamToday();
        var valid = task.ValidateReschedule(request.NewExecutionDate, todayInVietnam);
        if (valid.IsFailure)
        {
            return Result.Failure<RescheduleCareTaskResponse>(valid.Error);
        }

        if (seasonId.HasValue && stageId.HasValue && task.ExpectedCareId is { } expectedCareId)
        {
            var season = await cropSeasonRepository.GetForRoutineCareTaskAsync(
                seasonId.Value, stageId.Value, expectedCareId, cancellationToken);
            if (season?.Zone?.MemberOrchardId != orchardId || season.Zone.MemberOrchard?.OwnerId != currentUser.Id)
            {
                return Result.Failure<RescheduleCareTaskResponse>(CareTaskErrors.NotFound(request.Id));
            }

            var expectedCare = season.Stages.FirstOrDefault(stage => stage.Id == stageId)?.ExpectedCares
                .FirstOrDefault(care => care.Id == expectedCareId);
            if (expectedCare is null || (task.ExpectedCareOccurrenceNumber ?? 1) != expectedCare.OccurrenceNumber)
            {
                await scheduling.RecordPhiDenialAsync(season.Id, expectedCareId, request.NewExecutionDate,
                    CropSeasonErrors.PhiEvidenceInsufficient, cancellationToken);
                return Result.Failure<RescheduleCareTaskResponse>(CropSeasonErrors.PhiEvidenceInsufficient);
            }

            if (task.ExpectedCareOccurrenceNumber != expectedCare.OccurrenceNumber ||
                !expectedCare.IsWithinDueWindow(request.NewExecutionDate))
            {
                return Result.Failure<RescheduleCareTaskResponse>(CareTaskErrors.ExecutionDateOutsideDueWindow);
            }

            var action = RoutineCareTaskScheduling.ResolvePinnedAction(season, expectedCare);
            var error = await scheduling.AssessPhiAsync(
                season, stageId.Value, expectedCare, action, previousExecutionDate ?? expectedCare.ExpectedDate,
                request.NewExecutionDate, cancellationToken);
            if (error != Error.None)
            {
                return Result.Failure<RescheduleCareTaskResponse>(error);
            }
        }
        var rescheduleResult = task.Reschedule(request.NewExecutionDate, todayInVietnam);
        if (rescheduleResult.IsFailure)
        {
            return Result.Failure<RescheduleCareTaskResponse>(rescheduleResult.Error);
        }

        var history = ChangeHistory.Create(
            entityType: "CareTask",
            entityId: task.Id,
            action: "Update",
            changedFields: "ExecutionDate",
            oldValues: JsonSerializer.Serialize(new { ExecutionDate = previousExecutionDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }),
            newValues: JsonSerializer.Serialize(new { ExecutionDate = request.NewExecutionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }),
            reason: request.Reason,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new RescheduleCareTaskResponse(() => RowVersionHelper.ToBase64(task.RowVersion))
        {
            Id = task.Id,
            ExecutionDate = request.NewExecutionDate
        });
    }
}

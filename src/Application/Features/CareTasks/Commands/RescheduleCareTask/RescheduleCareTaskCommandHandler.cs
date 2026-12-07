using System.Globalization;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.DTOs;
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
    IClientIpProvider clientIpProvider)
    : IRequestHandler<RescheduleCareTaskCommand, Result<RescheduleCareTaskResponseDto>>
{
    public async Task<Result<RescheduleCareTaskResponseDto>> Handle(
        RescheduleCareTaskCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<RescheduleCareTaskResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        var task = await careTaskRepository.GetWithDetailsByIdAsync(request.Id, cancellationToken);
        if (task is null)
        {
            return Result.Failure<RescheduleCareTaskResponseDto>(CareTaskErrors.NotFound(request.Id));
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<RescheduleCareTaskResponseDto>(CareTaskErrors.NotFound(request.Id));
        }

        if (!task.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<RescheduleCareTaskResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        var previousExecutionDate = task.ExecutionDate;
        var todayInVietnam = DateOnly.FromDateTime(timeProvider.GetUtcNow().ToOffset(TimeSpan.FromHours(7)).DateTime);
        var rescheduleResult = task.Reschedule(request.NewExecutionDate, todayInVietnam);
        if (rescheduleResult.IsFailure)
        {
            return Result.Failure<RescheduleCareTaskResponseDto>(rescheduleResult.Error);
        }

        var now = timeProvider.GetUtcNow();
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
            changedAt: now,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new RescheduleCareTaskResponseDto(() => RowVersionHelper.ToBase64(task.RowVersion))
        {
            Id = task.Id,
            ExecutionDate = request.NewExecutionDate
        });
    }
}

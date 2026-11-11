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

namespace HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskNotes;

internal sealed class UpdateCareTaskNotesCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider)
    : IRequestHandler<UpdateCareTaskNotesCommand, Result<UpdateCareTaskNotesResponseDto>>
{
    public async Task<Result<UpdateCareTaskNotesResponseDto>> Handle(
        UpdateCareTaskNotesCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<UpdateCareTaskNotesResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        var task = await careTaskRepository.GetWithDetailsByIdAsync(request.Id, cancellationToken);
        if (task is null)
        {
            return Result.Failure<UpdateCareTaskNotesResponseDto>(CareTaskErrors.NotFound(request.Id));
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<UpdateCareTaskNotesResponseDto>(CareTaskErrors.NotFound(request.Id));
        }

        if (!task.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<UpdateCareTaskNotesResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        if (task.Status is CareTaskStatus.Completed or CareTaskStatus.Verified or CareTaskStatus.Cancelled)
        {
            return Result.Failure<UpdateCareTaskNotesResponseDto>(CareTaskErrors.InvalidStatusTransition);
        }

        var oldNotes = task.Notes;
        var updateResult = task.UpdateNotes(request.Notes);
        if (updateResult.IsFailure)
        {
            return Result.Failure<UpdateCareTaskNotesResponseDto>(updateResult.Error);
        }

        var now = timeProvider.GetUtcNow();
        var history = ChangeHistory.Create(
            entityType: "CareTask",
            entityId: task.Id,
            action: "Update",
            changedFields: "Notes",
            oldValues: oldNotes is not null ? JsonSerializer.Serialize(new { Notes = oldNotes }) : null,
            newValues: task.Notes is not null ? JsonSerializer.Serialize(new { Notes = task.Notes }) : null,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new UpdateCareTaskNotesResponseDto(() => RowVersionHelper.ToBase64(task.RowVersion))
        {
            Id = task.Id,
            Notes = task.Notes
        });
    }
}

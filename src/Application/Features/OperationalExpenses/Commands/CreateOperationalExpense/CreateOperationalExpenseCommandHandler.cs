using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OperationalExpenses.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.OperationalExpenses.Commands.CreateOperationalExpense;

internal sealed class CreateOperationalExpenseCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IOperationalExpenseRepository expenseRepository,
    ICareTaskRepository taskRepository,
    IZoneRepository zoneRepository,
    ICropSeasonRepository cropSeasonRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider clock) : IRequestHandler<CreateOperationalExpenseCommand, Result<CreateOperationalExpenseResponseDto>>
{
    public async Task<Result<CreateOperationalExpenseResponseDto>> Handle(
        CreateOperationalExpenseCommand request,
        CancellationToken cancellationToken)
    {
        var orchard = await orchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            // Operational expenses are private to the orchard owner (GBR-102); a foreign orchard must look like a missing one.
            return Result.Failure<CreateOperationalExpenseResponseDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        CareTask? task = null;
        if (request.RelatedCareTaskId is { } taskId)
        {
            task = await taskRepository.GetByIdAsync(taskId, cancellationToken);
            if (task is null || task.MemberOrchardId != orchard.Id)
            {
                return Result.Failure<CreateOperationalExpenseResponseDto>(CareTaskErrors.NotFound(taskId));
            }
        }

        Zone? zone = null;
        if (request.RelatedZoneId is { } zoneId)
        {
            zone = await zoneRepository.GetByIdWithoutRowsAsync(zoneId, cancellationToken);
            if (zone is null || zone.MemberOrchardId != orchard.Id)
            {
                return Result.Failure<CreateOperationalExpenseResponseDto>(ZoneErrors.NotFound(zoneId));
            }
        }

        CropSeason? season = null;
        if (request.RelatedCropSeasonId is { } seasonId)
        {
            season = await cropSeasonRepository.GetByIdAsync(seasonId, cancellationToken);
            if (season is null)
            {
                return Result.Failure<CreateOperationalExpenseResponseDto>(CropSeasonErrors.NotFound(seasonId));
            }

            // Loading the season's zone resolves ownership and lets the tracked season expose its Zone to the domain check.
            var seasonZone = await zoneRepository.GetByIdWithoutRowsAsync(season.ZoneId, cancellationToken);
            if (seasonZone is null || seasonZone.MemberOrchardId != orchard.Id)
            {
                return Result.Failure<CreateOperationalExpenseResponseDto>(CropSeasonErrors.NotFound(seasonId));
            }
        }

        var expenseDate = request.ExpenseDate ?? throw new InvalidOperationException("Expense date is required.");
        var amount = request.Amount ?? throw new InvalidOperationException("Expense amount is required.");
        var category = request.Category ?? throw new InvalidOperationException("Expense category is required.");

        var createResult = OperationalExpense.Create(
            orchard.Id,
            expenseDate,
            amount,
            category,
            request.Note,
            request.RelatedZoneId,
            request.RelatedCropSeasonId,
            request.RelatedCareTaskId,
            relatedCropSeason: season,
            relatedZone: zone,
            relatedCareTask: task);

        if (createResult.IsFailure)
        {
            return Result.Failure<CreateOperationalExpenseResponseDto>(createResult.Error);
        }

        var expense = createResult.Value;
        await expenseRepository.AddAsync(expense, cancellationToken);

        var newValues = new Dictionary<string, object?>
        {
            [nameof(OperationalExpense.ExpenseDate)] = expense.ExpenseDate,
            [nameof(OperationalExpense.Amount)] = expense.Amount,
            [nameof(OperationalExpense.Category)] = expense.Category.ToString(),
            [nameof(OperationalExpense.Note)] = expense.Note,
            [nameof(OperationalExpense.RelatedCareTaskId)] = expense.RelatedCareTaskId,
            [nameof(OperationalExpense.RelatedZoneId)] = expense.RelatedZoneId,
            [nameof(OperationalExpense.RelatedCropSeasonId)] = expense.RelatedCropSeasonId
        };

        var history = ChangeHistory.Create(
            entityType: nameof(OperationalExpense),
            entityId: expense.Id,
            action: "Create",
            changedFields: $"{nameof(OperationalExpense.ExpenseDate)},{nameof(OperationalExpense.Amount)},{nameof(OperationalExpense.Category)},{nameof(OperationalExpense.Note)},{nameof(OperationalExpense.RelatedCareTaskId)},{nameof(OperationalExpense.RelatedZoneId)},{nameof(OperationalExpense.RelatedCropSeasonId)}",
            oldValues: null,
            newValues: JsonSerializer.Serialize(newValues),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await historyRepository.AddAsync(history, cancellationToken);

        return Result.Success(new CreateOperationalExpenseResponseDto(expense.Id));
    }
}

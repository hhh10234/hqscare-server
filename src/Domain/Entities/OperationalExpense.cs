using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class OperationalExpense : BaseEntity
{
    private OperationalExpense()
    {
    }

    private OperationalExpense(
        Guid id,
        Guid memberOrchardId,
        DateOnly expenseDate,
        decimal amount,
        ExpenseCategory category,
        string? note,
        Guid? relatedZoneId,
        Guid? relatedCropSeasonId,
        Guid? relatedCareTaskId)
        : base(id)
    {
        MemberOrchardId = memberOrchardId;
        ExpenseDate = expenseDate;
        Amount = amount;
        Category = category;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RelatedZoneId = relatedZoneId;
        RelatedCropSeasonId = relatedCropSeasonId;
        RelatedCareTaskId = relatedCareTaskId;
    }

    public const int MaxNoteLength = 500;

    public Guid MemberOrchardId { get; private set; }

    public DateOnly ExpenseDate { get; private set; }

    public decimal Amount { get; private set; }

    public ExpenseCategory Category { get; private set; }

    public string? Note { get; private set; }

    public Guid? RelatedZoneId { get; private set; }

    public Guid? RelatedCropSeasonId { get; private set; }

    public Guid? RelatedCareTaskId { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public MemberOrchard? MemberOrchard { get; private set; }

    public Zone? RelatedZone { get; private set; }

    public CropSeason? RelatedCropSeason { get; private set; }

    public CareTask? RelatedCareTask { get; private set; }

    public static Result<OperationalExpense> Create(
        Guid memberOrchardId,
        DateOnly expenseDate,
        decimal amount,
        ExpenseCategory category,
        string? note = null,
        Guid? relatedZoneId = null,
        Guid? relatedCropSeasonId = null,
        Guid? relatedCareTaskId = null,
        CropSeason? relatedCropSeason = null,
        Zone? relatedZone = null,
        CareTask? relatedCareTask = null)
    {
        if (amount <= 0m)
        {
            return Result.Failure<OperationalExpense>(OperationalExpenseErrors.InvalidAmount);
        }

        if (!Enum.IsDefined(category))
        {
            return Result.Failure<OperationalExpense>(OperationalExpenseErrors.CategoryRequired);
        }

        if (relatedCareTaskId.HasValue)
        {
            if (relatedCareTask == null)
            {
                return Result.Failure<OperationalExpense>(OperationalExpenseErrors.RelatedCareTaskRequired);
            }

            if (relatedCareTask.Id != relatedCareTaskId.Value)
            {
                return Result.Failure<OperationalExpense>(OperationalExpenseErrors.CareTaskMismatch);
            }

            if (relatedCareTask.MemberOrchardId != memberOrchardId)
            {
                return Result.Failure<OperationalExpense>(OperationalExpenseErrors.CrossOrchardCareTask);
            }
        }

        if (relatedZoneId.HasValue)
        {
            if (relatedZone == null)
            {
                return Result.Failure<OperationalExpense>(Error.Validation("OperationalExpense.RelatedZoneRequired", "Related zone entity is required to validate orchard ownership."));
            }

            if (relatedZone.Id != relatedZoneId.Value)
            {
                return Result.Failure<OperationalExpense>(Error.Validation("OperationalExpense.ZoneMismatch", "Related zone identifier does not match."));
            }

            if (relatedZone.MemberOrchardId != memberOrchardId)
            {
                return Result.Failure<OperationalExpense>(Error.Validation("OperationalExpense.CrossOrchardZone", "Related zone must belong to the same member orchard as the operational expense."));
            }
        }

        if (relatedCropSeasonId.HasValue)
        {
            if (relatedCropSeason == null)
            {
                return Result.Failure<OperationalExpense>(Error.Validation("OperationalExpense.RelatedCropSeasonRequired", "Related crop season entity is required to validate orchard ownership."));
            }

            if (relatedCropSeason.Id != relatedCropSeasonId.Value)
            {
                return Result.Failure<OperationalExpense>(Error.Validation("OperationalExpense.CropSeasonMismatch", "Related crop season identifier does not match."));
            }

            var seasonOrchardId = relatedCropSeason.Zone?.MemberOrchardId ?? relatedCropSeason.BaselineLifecycle?.MemberOrchardId;
            if (!seasonOrchardId.HasValue)
            {
                return Result.Failure<OperationalExpense>(Error.Validation("OperationalExpense.CropSeasonOrchardUnverifiable", "Related crop season must have its Zone or BaselineLifecycle loaded to verify orchard ownership."));
            }

            if (seasonOrchardId.Value != memberOrchardId)
            {
                return Result.Failure<OperationalExpense>(CropSeasonErrors.CrossOrchardExpense);
            }
        }

        var expense = new OperationalExpense(
            Guid.NewGuid(),
            memberOrchardId,
            expenseDate,
            amount,
            category,
            note,
            relatedZoneId,
            relatedCropSeasonId,
            relatedCareTaskId);

        return Result.Success(expense);
    }
}

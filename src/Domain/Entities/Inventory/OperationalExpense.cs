using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class OperationalExpense : BaseEntity, ISoftDeletable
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

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public Guid? DeletedBy { get; private set; }

    public MemberOrchard? MemberOrchard { get; private set; }

    public Zone? RelatedZone { get; private set; }

    public CropSeason? RelatedCropSeason { get; private set; }

    public CareTask? RelatedCareTask { get; private set; }

    public void Correct(DateOnly expenseDate, decimal amount, ExpenseCategory category, string? note)
    {
        ExpenseDate = expenseDate;
        Amount = amount;
        Category = category;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public void Void(Guid actorId, DateTimeOffset utcNow)
    {
        IsDeleted = true;
        DeletedAt = utcNow;
        DeletedBy = actorId;
    }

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

            if (relatedCareTask.Status == CareTaskStatus.Cancelled)
            {
                return Result.Failure<OperationalExpense>(OperationalExpenseErrors.RelatedCareTaskCancelled);
            }
        }

        if (relatedZoneId.HasValue)
        {
            if (relatedZone == null)
            {
                return Result.Failure<OperationalExpense>(OperationalExpenseErrors.RelatedZoneRequired);
            }

            if (relatedZone.Id != relatedZoneId.Value)
            {
                return Result.Failure<OperationalExpense>(OperationalExpenseErrors.ZoneMismatch);
            }

            if (relatedZone.MemberOrchardId != memberOrchardId)
            {
                return Result.Failure<OperationalExpense>(OperationalExpenseErrors.CrossOrchardZone);
            }
        }

        if (relatedCropSeasonId.HasValue)
        {
            if (relatedCropSeason == null)
            {
                return Result.Failure<OperationalExpense>(OperationalExpenseErrors.RelatedCropSeasonRequired);
            }

            if (relatedCropSeason.Id != relatedCropSeasonId.Value)
            {
                return Result.Failure<OperationalExpense>(OperationalExpenseErrors.CropSeasonMismatch);
            }

            var seasonOrchardId = relatedCropSeason.Zone?.MemberOrchardId;
            if (!seasonOrchardId.HasValue)
            {
                return Result.Failure<OperationalExpense>(OperationalExpenseErrors.CropSeasonOrchardUnverifiable);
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

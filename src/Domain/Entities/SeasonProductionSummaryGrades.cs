using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

public sealed class SeasonProductionSummaryGrades : BaseEntity
{
    public const int MaxGradeNameLength = 50;

    private SeasonProductionSummaryGrades()
    {
    }

    internal SeasonProductionSummaryGrades(
        Guid id,
        Guid seasonProductionSummaryId,
        Guid harvestGradeId,
        string gradeName,
        decimal quantity)
        : base(id)
    {
        SeasonProductionSummaryId = seasonProductionSummaryId;
        HarvestGradeId = harvestGradeId;
        GradeName = gradeName.Trim();
        Quantity = quantity;
    }

    public Guid SeasonProductionSummaryId { get; private set; }

    public Guid HarvestGradeId { get; private set; }

    public string GradeName { get; private set; } = string.Empty;

    public decimal Quantity { get; private set; }

    public SeasonProductionSummary? SeasonProductionSummary { get; private set; }

    public HarvestGrade? HarvestGrade { get; private set; }

    public static Result<SeasonProductionSummaryGrades> Create(
        Guid seasonProductionSummaryId,
        Guid harvestGradeId,
        string gradeName,
        decimal quantity)
    {
        if (seasonProductionSummaryId == Guid.Empty)
        {
            return Result.Failure<SeasonProductionSummaryGrades>(SeasonProductionSummaryGradesErrors.SummaryIdRequired);
        }

        if (harvestGradeId == Guid.Empty)
        {
            return Result.Failure<SeasonProductionSummaryGrades>(SeasonProductionSummaryGradesErrors.GradeIdRequired);
        }

        if (string.IsNullOrWhiteSpace(gradeName))
        {
            return Result.Failure<SeasonProductionSummaryGrades>(SeasonProductionSummaryGradesErrors.GradeNameRequired);
        }

        var trimmedName = gradeName.Trim();
        if (trimmedName.Length > MaxGradeNameLength)
        {
            return Result.Failure<SeasonProductionSummaryGrades>(SeasonProductionSummaryGradesErrors.GradeNameExceedsLength);
        }

        if (quantity <= 0m)
        {
            return Result.Failure<SeasonProductionSummaryGrades>(SeasonProductionSummaryGradesErrors.QuantityMustBePositive);
        }

        if (!HarvestMassUnit.HasValidScale(quantity, 4))
        {
            return Result.Failure<SeasonProductionSummaryGrades>(SeasonProductionSummaryGradesErrors.QuantityScaleExceeded);
        }

        if (quantity > HarvestMassUnit.MaxAllowedQuantity)
        {
            return Result.Failure<SeasonProductionSummaryGrades>(SeasonProductionSummaryGradesErrors.QuantityExceedsAllowedRange);
        }

        return Result.Success(new SeasonProductionSummaryGrades(
            Guid.NewGuid(),
            seasonProductionSummaryId,
            harvestGradeId,
            trimmedName,
            quantity));
    }
}

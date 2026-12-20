using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

public sealed class SeasonProductionSummary : BaseEntity
{
    private readonly List<SeasonProductionSummaryGrades> _summaryGrades = [];

    private SeasonProductionSummary()
    {
    }

    private SeasonProductionSummary(
        Guid id,
        Guid cropSeasonId,
        decimal totalYield,
        DateOnly publicationDate,
        DateTimeOffset publishedAt,
        Guid publishedByUserId)
        : base(id)
    {
        CropSeasonId = cropSeasonId;
        TotalYield = totalYield;
        PublicationDate = publicationDate;
        PublishedAt = publishedAt;
        PublishedByUserId = publishedByUserId;
        IsPublished = true;
    }

    public Guid CropSeasonId { get; private set; }

    public decimal TotalYield { get; private set; }

    public DateOnly PublicationDate { get; private set; }

    public DateTimeOffset PublishedAt { get; private set; }

    public Guid PublishedByUserId { get; private set; }

    public bool IsPublished { get; private set; } = true;

    public byte[] RowVersion { get; private set; } = [];

    public CropSeason? CropSeason { get; private set; }

    public User? PublishedByUser { get; private set; }

    public IReadOnlyCollection<SeasonProductionSummaryGrades> SummaryGrades => _summaryGrades.AsReadOnly();

    public static Result<SeasonProductionSummary> Create(
        Guid cropSeasonId,
        decimal totalYield,
        DateOnly publicationDate,
        DateTimeOffset publishedAt,
        Guid publishedByUserId,
        IEnumerable<(Guid HarvestGradeId, string GradeName, decimal Quantity)> summaryGrades,
        bool hasHarvestRecords)
    {
        if (!hasHarvestRecords)
        {
            return Result.Failure<SeasonProductionSummary>(SeasonProductionSummaryErrors.NoHarvestRecords);
        }

        if (cropSeasonId == Guid.Empty)
        {
            return Result.Failure<SeasonProductionSummary>(SeasonProductionSummaryErrors.CropSeasonIdRequired);
        }

        if (publishedByUserId == Guid.Empty)
        {
            return Result.Failure<SeasonProductionSummary>(SeasonProductionSummaryErrors.PublishedByUserIdRequired);
        }

        if (totalYield <= 0m)
        {
            return Result.Failure<SeasonProductionSummary>(SeasonProductionSummaryErrors.TotalYieldMustBePositive);
        }

        if (!HarvestMassUnit.HasValidScale(totalYield, 4))
        {
            return Result.Failure<SeasonProductionSummary>(SeasonProductionSummaryErrors.TotalYieldScaleExceeded);
        }

        if (totalYield > HarvestMassUnit.MaxAllowedQuantity)
        {
            return Result.Failure<SeasonProductionSummary>(SeasonProductionSummaryErrors.TotalYieldExceedsAllowedRange);
        }

        var gradeList = summaryGrades.ToList();
        var summary = new SeasonProductionSummary(
            Guid.NewGuid(),
            cropSeasonId,
            totalYield,
            publicationDate,
            publishedAt,
            publishedByUserId);

        foreach (var (gradeId, gradeName, qty) in gradeList)
        {
            var childResult = SeasonProductionSummaryGrades.Create(summary.Id, gradeId, gradeName, qty);
            if (childResult.IsFailure)
            {
                return Result.Failure<SeasonProductionSummary>(childResult.Error);
            }

            summary._summaryGrades.Add(childResult.Value);
        }

        return Result.Success(summary);
    }
}

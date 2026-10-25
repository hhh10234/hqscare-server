using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

public sealed class ExpectedCare : BaseEntity
{
    private ExpectedCare()
    {
    }

    private ExpectedCare(
        Guid id,
        Guid cropSeasonStageId,
        Guid careActionId,
        DateOnly expectedDate)
        : base(id)
    {
        CropSeasonStageId = cropSeasonStageId;
        CareActionId = careActionId;
        ExpectedDate = expectedDate;
    }

    public Guid CropSeasonStageId { get; private set; }

    public Guid CareActionId { get; private set; }

    public DateOnly ExpectedDate { get; private set; }

    public CropSeasonStage? CropSeasonStage { get; private set; }

    public CareAction? CareAction { get; private set; }

    internal static ExpectedCare Create(
        Guid cropSeasonStageId,
        Guid careActionId,
        DateOnly expectedDate)
    {
        return new ExpectedCare(
            Guid.NewGuid(),
            cropSeasonStageId,
            careActionId,
            expectedDate);
    }

    internal void UpdateDate(DateOnly newDate)
    {
        ExpectedDate = newDate;
    }
}

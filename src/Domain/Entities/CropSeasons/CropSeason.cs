using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed partial class CropSeason : BaseEntity
{
    private readonly List<CropSeasonStage> _stages = [];

    private CropSeason()
    {
    }

    private CropSeason(
        Guid id,
        Guid zoneId,
        Guid varietyId,
        Guid currentLifecycleStageId,
        Guid baselineLifecycleId,
        Guid initialSeasonalStageId,
        string seasonName,
        DateOnly startDate,
        DateOnly? endDate)
        : base(id)
    {
        ZoneId = zoneId;
        VarietyId = varietyId;
        CurrentLifecycleStageId = currentLifecycleStageId;
        BaselineLifecycleId = baselineLifecycleId;
        InitialSeasonalStageId = initialSeasonalStageId;
        SeasonName = seasonName.Trim();
        StartDate = startDate;
        EndDate = endDate;
        Status = CropSeasonStatus.Active;
    }

    public const int MaxSeasonNameLength = 150;

    public Guid ZoneId { get; private set; }

    public Guid VarietyId { get; private set; }

    public Guid CurrentLifecycleStageId { get; private set; }

    public Guid BaselineLifecycleId { get; private set; }

    public Guid InitialSeasonalStageId { get; private set; }

    public string SeasonName { get; private set; } = string.Empty;

    public DateOnly StartDate { get; private set; }

    public DateOnly? EndDate { get; private set; }

    public CropSeasonStatus Status { get; private set; } = CropSeasonStatus.Active;

    public byte[] RowVersion { get; private set; } = [];

    public Zone? Zone { get; internal set; }

    public Variety? Variety { get; private set; }

    public LifecycleStage? CurrentLifecycleStage { get; private set; }

    public VarietyLifecycle? BaselineLifecycle { get; internal set; }

    public SeasonalStage? InitialSeasonalStage { get; private set; }

    public SeasonalCarePlan? CarePlan { get; private set; }

    public IReadOnlyCollection<CropSeasonStage> Stages => _stages.AsReadOnly();

    public Result Rename(string? seasonName)
    {
        if (Status != CropSeasonStatus.Active)
        {
            return Result.Failure(CropSeasonErrors.SeasonNotActive);
        }

        var normalizedName = seasonName?.Trim();
        if (string.IsNullOrEmpty(normalizedName))
        {
            return Result.Failure(CropSeasonErrors.SeasonNameRequired);
        }

        if (normalizedName.Length > MaxSeasonNameLength)
        {
            return Result.Failure(CropSeasonErrors.SeasonNameTooLong);
        }

        SeasonName = normalizedName;
        return Result.Success();
    }

    public Result ReplaceSetup(CropSeason proposed)
    {
        var result = Rename(proposed.SeasonName);
        if (result.IsFailure)
        {
            return result;
        }

        ZoneId = proposed.ZoneId;
        VarietyId = proposed.VarietyId;
        CurrentLifecycleStageId = proposed.CurrentLifecycleStageId;
        BaselineLifecycleId = proposed.BaselineLifecycleId;
        InitialSeasonalStageId = proposed.InitialSeasonalStageId;
        StartDate = proposed.StartDate;
        EndDate = proposed.EndDate;
        Zone = proposed.Zone;
        BaselineLifecycle = proposed.BaselineLifecycle;
        return Result.Success();
    }

    public Result Cancel()
    {
        if (Status != CropSeasonStatus.Active)
        {
            return Result.Failure(CropSeasonErrors.SeasonNotActive);
        }

        Status = CropSeasonStatus.Cancelled;
        return Result.Success();
    }
}

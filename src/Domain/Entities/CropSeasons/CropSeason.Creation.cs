using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed partial class CropSeason
{
    public static Result<CropSeason> Create(
        Guid zoneId,
        Guid varietyId,
        Guid currentLifecycleStageId,
        Guid baselineLifecycleId,
        Guid initialSeasonalStageId,
        string seasonName,
        DateOnly startDate,
        DateOnly? endDate = null,
        VarietyLifecycle? baselineLifecycle = null,
        Zone? zone = null)
    {
        if (zoneId == Guid.Empty)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.ZoneIdRequired", "Zone identifier cannot be empty."));
        }

        if (varietyId == Guid.Empty)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.VarietyIdRequired", "Variety identifier cannot be empty."));
        }

        if (currentLifecycleStageId == Guid.Empty)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.CurrentLifecycleStageIdRequired", "Current lifecycle stage identifier cannot be empty."));
        }

        if (baselineLifecycleId == Guid.Empty)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.BaselineLifecycleIdRequired", "Baseline lifecycle identifier cannot be empty."));
        }

        if (initialSeasonalStageId == Guid.Empty)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.InitialSeasonalStageIdRequired", "Initial seasonal stage identifier cannot be empty."));
        }

        if (string.IsNullOrWhiteSpace(seasonName))
        {
            return Result.Failure<CropSeason>(CropSeasonErrors.SeasonNameRequired);
        }

        if (endDate.HasValue && endDate.Value < startDate)
        {
            return Result.Failure<CropSeason>(CropSeasonErrors.InvalidDates);
        }

        if (baselineLifecycle == null)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.BaselineLifecycleRequired", "Baseline lifecycle is required to validate stage hierarchy."));
        }

        if (zone == null)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.ZoneRequired", "Zone is required to validate orchard boundary."));
        }

        if (baselineLifecycle.Id != baselineLifecycleId)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.BaselineLifecycleMismatch", "Baseline lifecycle identifier does not match."));
        }

        if (baselineLifecycle.VarietyId != varietyId)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.VarietyMismatch", "Baseline lifecycle variety does not match season variety."));
        }

        if (zone.Id != zoneId)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.ZoneMismatch", "Zone identifier does not match."));
        }

        if (baselineLifecycle.Status != ProtocolLifecycleStatus.Published)
        {
            return Result.Failure<CropSeason>(CropSeasonErrors.ProtocolNotPublished);
        }

        var lifecycleStage = baselineLifecycle.Stages.FirstOrDefault(s => s.Id == currentLifecycleStageId);
        if (lifecycleStage == null)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.LifecycleStageNotFound", "Current lifecycle stage does not belong to the baseline lifecycle."));
        }

        var seasonalStage = lifecycleStage.SeasonalStages.FirstOrDefault(s => s.Id == initialSeasonalStageId);
        if (seasonalStage == null)
        {
            return Result.Failure<CropSeason>(CropSeasonErrors.InitialSeasonalStageMismatch);
        }

        var season = new CropSeason(
            Guid.NewGuid(),
            zoneId,
            varietyId,
            currentLifecycleStageId,
            baselineLifecycleId,
            initialSeasonalStageId,
            seasonName,
            startDate,
            endDate);

        season.Zone = zone;
        season.BaselineLifecycle = baselineLifecycle;

        return Result.Success(season);
    }
}

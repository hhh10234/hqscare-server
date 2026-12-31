using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

public sealed class HarvestRecord : BaseEntity
{
    public const int MaxCorrectionReasonLength = 500;
    public const int MaxPhiWarningDetailsLength = 500;

    private HarvestRecord()
    {
    }

    private HarvestRecord(
        Guid id,
        Guid cropSeasonId,
        Guid zoneId,
        Guid measurementUnitId,
        DateOnly harvestDate,
        decimal enteredQuantity,
        decimal totalHarvestedQuantity,
        decimal? estimatedDiscardedQuantity,
        string? correctionReason)
        : base(id)
    {
        CropSeasonId = cropSeasonId;
        ZoneId = zoneId;
        MeasurementUnitId = measurementUnitId;
        HarvestDate = harvestDate;
        EnteredQuantity = enteredQuantity;
        TotalHarvestedQuantity = totalHarvestedQuantity;
        EstimatedDiscardedQuantity = estimatedDiscardedQuantity;
        CorrectionReason = string.IsNullOrWhiteSpace(correctionReason) ? null : correctionReason.Trim();
    }

    public Guid CropSeasonId { get; private set; }

    public Guid ZoneId { get; private set; }

    public Guid MeasurementUnitId { get; private set; }

    public DateOnly HarvestDate { get; private set; }

    public decimal EnteredQuantity { get; private set; }

    public decimal TotalHarvestedQuantity { get; private set; }

    public decimal? EstimatedDiscardedQuantity { get; private set; }

    public string? CorrectionReason { get; private set; }

    public bool HasPhiWarning { get; private set; }

    public string? PhiWarningDetails { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public CropSeason? CropSeason { get; private set; }

    public Zone? Zone { get; private set; }

    public Unit? MeasurementUnit { get; private set; }

    public static Result<HarvestRecord> Create(
        Guid cropSeasonId,
        Guid zoneId,
        Guid measurementUnitId,
        string unitCode,
        DateOnly harvestDate,
        decimal enteredQuantity,
        CropSeason cropSeason,
        decimal? estimatedDiscardedQuantity = null)
    {
        if (cropSeason is null)
        {
            return Result.Failure<HarvestRecord>(HarvestRecordErrors.CropSeasonRequired);
        }

        if (cropSeasonId == Guid.Empty)
        {
            return Result.Failure<HarvestRecord>(HarvestRecordErrors.CropSeasonIdRequired);
        }

        if (cropSeason.Id != cropSeasonId)
        {
            return Result.Failure<HarvestRecord>(HarvestRecordErrors.CropSeasonIdMismatch);
        }

        if (zoneId == Guid.Empty)
        {
            return Result.Failure<HarvestRecord>(HarvestRecordErrors.ZoneIdRequired);
        }

        if (cropSeason.ZoneId != zoneId)
        {
            return Result.Failure<HarvestRecord>(HarvestRecordErrors.ZoneMismatchCropSeason);
        }

        if (cropSeason.Zone is not null && cropSeason.Zone.Id != zoneId)
        {
            return Result.Failure<HarvestRecord>(HarvestRecordErrors.ZoneMismatchCropSeason);
        }

        if (measurementUnitId == Guid.Empty)
        {
            return Result.Failure<HarvestRecord>(HarvestRecordErrors.MeasurementUnitIdRequired);
        }

        if (cropSeason.Status != CropSeasonStatus.Active)
        {
            return Result.Failure<HarvestRecord>(HarvestRecordErrors.SeasonClosed);
        }

        if (harvestDate < cropSeason.StartDate)
        {
            return Result.Failure<HarvestRecord>(HarvestRecordErrors.HarvestDateBeforeSeasonStart);
        }

        var totalResult = NormalizeAndValidateWeight(unitCode, enteredQuantity, estimatedDiscardedQuantity);
        if (totalResult.IsFailure)
        {
            return Result.Failure<HarvestRecord>(totalResult.Error);
        }

        var totalHarvestedQuantity = totalResult.Value;

        var record = new HarvestRecord(
            Guid.NewGuid(),
            cropSeasonId,
            zoneId,
            measurementUnitId,
            harvestDate,
            enteredQuantity,
            totalHarvestedQuantity,
            estimatedDiscardedQuantity,
            correctionReason: null);

        return Result.Success(record);
    }

    public Result<HarvestRecordCorrectionSnapshot> Correct(
        Guid measurementUnitId,
        string unitCode,
        decimal enteredQuantity,
        decimal? estimatedDiscardedQuantity,
        string correctionReason,
        CropSeason cropSeason)
    {
        if (cropSeason is null)
        {
            return Result.Failure<HarvestRecordCorrectionSnapshot>(HarvestRecordErrors.CropSeasonRequired);
        }

        if (cropSeason.Id != CropSeasonId)
        {
            return Result.Failure<HarvestRecordCorrectionSnapshot>(HarvestRecordErrors.CropSeasonIdMismatch);
        }

        if (cropSeason.ZoneId != ZoneId)
        {
            return Result.Failure<HarvestRecordCorrectionSnapshot>(HarvestRecordErrors.ZoneMismatchCropSeason);
        }

        if (cropSeason.Zone is not null && cropSeason.Zone.Id != ZoneId)
        {
            return Result.Failure<HarvestRecordCorrectionSnapshot>(HarvestRecordErrors.ZoneMismatchCropSeason);
        }

        if (measurementUnitId == Guid.Empty)
        {
            return Result.Failure<HarvestRecordCorrectionSnapshot>(HarvestRecordErrors.MeasurementUnitIdRequired);
        }

        if (string.IsNullOrWhiteSpace(correctionReason))
        {
            return Result.Failure<HarvestRecordCorrectionSnapshot>(HarvestRecordErrors.CorrectionReasonRequired);
        }

        var trimmedReason = correctionReason.Trim();
        if (trimmedReason.Length > MaxCorrectionReasonLength)
        {
            return Result.Failure<HarvestRecordCorrectionSnapshot>(HarvestRecordErrors.CorrectionReasonExceedsLength);
        }

        var totalResult = NormalizeAndValidateWeight(unitCode, enteredQuantity, estimatedDiscardedQuantity);
        if (totalResult.IsFailure)
        {
            return Result.Failure<HarvestRecordCorrectionSnapshot>(totalResult.Error);
        }

        var totalHarvestedQuantity = totalResult.Value;

        var oldScalars = new HarvestRecordScalarSnapshot(
            MeasurementUnitId,
            EnteredQuantity,
            TotalHarvestedQuantity,
            EstimatedDiscardedQuantity);

        var newScalars = new HarvestRecordScalarSnapshot(
            measurementUnitId,
            enteredQuantity,
            totalHarvestedQuantity,
            estimatedDiscardedQuantity);

        MeasurementUnitId = measurementUnitId;
        EnteredQuantity = enteredQuantity;
        TotalHarvestedQuantity = totalHarvestedQuantity;
        EstimatedDiscardedQuantity = estimatedDiscardedQuantity;
        CorrectionReason = trimmedReason;

        var snapshot = new HarvestRecordCorrectionSnapshot(
            Id,
            trimmedReason,
            oldScalars,
            newScalars);

        return Result.Success(snapshot);
    }

    private static Result<decimal> NormalizeAndValidateWeight(
        string unitCode,
        decimal enteredQuantity,
        decimal? discardedQuantity)
    {
        var normalizedWeight = HarvestMassUnit.NormalizeToKg(unitCode, enteredQuantity);
        if (normalizedWeight.IsFailure)
        {
            return normalizedWeight;
        }

        var totalHarvestedQuantity = Math.Round(normalizedWeight.Value, 4, MidpointRounding.ToEven);

        if (discardedQuantity is { } discarded)
        {
            if (discarded < 0m)
            {
                return Result.Failure<decimal>(HarvestRecordErrors.DiscardedQuantityMustBeNonNegative);
            }

            if (!HarvestMassUnit.HasValidScale(discarded, 4))
            {
                return Result.Failure<decimal>(HarvestRecordErrors.DiscardedQuantityScaleExceeded);
            }

            if (discarded > HarvestMassUnit.MaxAllowedQuantity)
            {
                return Result.Failure<decimal>(HarvestRecordErrors.DiscardedQuantityExceedsAllowedRange);
            }

            if (discarded > totalHarvestedQuantity)
            {
                return Result.Failure<decimal>(HarvestRecordErrors.ExceedsTotalHarvested);
            }
        }

        return Result.Success(totalHarvestedQuantity);
    }

    public void SetPhiAssessment(bool hasPhiWarning, string? phiWarningDetails)
    {
        HasPhiWarning = hasPhiWarning;
        if (!hasPhiWarning || string.IsNullOrWhiteSpace(phiWarningDetails))
        {
            PhiWarningDetails = null;
            return;
        }

        var trimmed = phiWarningDetails.Trim();
        PhiWarningDetails = trimmed.Length > MaxPhiWarningDetailsLength
            ? string.Concat(trimmed.AsSpan(0, MaxPhiWarningDetailsLength - 3), "...")
            : trimmed;
    }
}

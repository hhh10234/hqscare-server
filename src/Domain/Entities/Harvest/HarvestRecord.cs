using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

public sealed class HarvestRecord : BaseEntity
{
    public const int MaxCorrectionReasonLength = 500;
    public const int MaxPhiWarningDetailsLength = 500;

    private readonly List<HarvestGradeQuantity> _gradeQuantities = [];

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

    public IReadOnlyCollection<HarvestGradeQuantity> GradeQuantities => _gradeQuantities.AsReadOnly();

    public static Result<HarvestRecord> Create(
        Guid cropSeasonId,
        Guid zoneId,
        Guid measurementUnitId,
        string unitCode,
        DateOnly harvestDate,
        decimal enteredQuantity,
        CropSeason cropSeason,
        decimal? estimatedDiscardedQuantity = null,
        IEnumerable<(HarvestGrade Grade, decimal Quantity)>? gradeBreakdowns = null)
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
        var breakdownList = gradeBreakdowns?.ToList() ?? [];
        var breakdownResult = ValidateBreakdowns(
            cropSeason, zoneId, breakdownList, totalHarvestedQuantity, estimatedDiscardedQuantity);
        if (breakdownResult.IsFailure)
        {
            return Result.Failure<HarvestRecord>(breakdownResult.Error);
        }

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

        foreach (var (grade, qty) in breakdownList)
        {
            record._gradeQuantities.Add(new HarvestGradeQuantity(
                Guid.NewGuid(),
                record.Id,
                grade.Id,
                qty));
        }

        return Result.Success(record);
    }

    public Result<HarvestRecordCorrectionSnapshot> Correct(
        Guid measurementUnitId,
        string unitCode,
        decimal enteredQuantity,
        decimal? estimatedDiscardedQuantity,
        IEnumerable<(HarvestGrade Grade, decimal Quantity)> gradeBreakdowns,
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
        var breakdownList = gradeBreakdowns.ToList();
        var breakdownResult = ValidateBreakdowns(
            cropSeason, ZoneId, breakdownList, totalHarvestedQuantity, estimatedDiscardedQuantity, _gradeQuantities);
        if (breakdownResult.IsFailure)
        {
            return Result.Failure<HarvestRecordCorrectionSnapshot>(breakdownResult.Error);
        }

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

        var oldGradeMap = _gradeQuantities.ToDictionary(g => g.HarvestGradeId, g => g.Quantity);
        var newGradeMap = new Dictionary<Guid, decimal>();
        foreach (var (grade, qty) in breakdownList)
        {
            newGradeMap[grade.Id] = qty;
        }

        var addedGrades = new List<HarvestGradeQuantitySnapshot>();
        var modifiedGrades = new List<HarvestGradeQuantitySnapshot>();
        var removedGrades = new List<HarvestGradeQuantitySnapshot>();

        foreach (var (gradeId, newQty) in newGradeMap)
        {
            if (oldGradeMap.TryGetValue(gradeId, out var oldQty))
            {
                if (oldQty != newQty)
                {
                    modifiedGrades.Add(new HarvestGradeQuantitySnapshot(gradeId, oldQty, newQty));
                }
            }
            else
            {
                addedGrades.Add(new HarvestGradeQuantitySnapshot(gradeId, 0m, newQty));
            }
        }

        foreach (var (gradeId, oldQty) in oldGradeMap)
        {
            if (!newGradeMap.ContainsKey(gradeId))
            {
                removedGrades.Add(new HarvestGradeQuantitySnapshot(gradeId, oldQty, 0m));
            }
        }

        MeasurementUnitId = measurementUnitId;
        EnteredQuantity = enteredQuantity;
        TotalHarvestedQuantity = totalHarvestedQuantity;
        EstimatedDiscardedQuantity = estimatedDiscardedQuantity;
        CorrectionReason = trimmedReason;

        _gradeQuantities.RemoveAll(g => !newGradeMap.ContainsKey(g.HarvestGradeId));

        foreach (var (grade, qty) in breakdownList)
        {
            var existing = _gradeQuantities.FirstOrDefault(g => g.HarvestGradeId == grade.Id);
            if (existing is not null)
            {
                var updateResult = existing.UpdateQuantity(qty);
                if (updateResult.IsFailure)
                {
                    return Result.Failure<HarvestRecordCorrectionSnapshot>(updateResult.Error);
                }
            }
            else
            {
                _gradeQuantities.Add(new HarvestGradeQuantity(
                    Guid.NewGuid(),
                    Id,
                    grade.Id,
                    qty));
            }
        }

        var snapshot = new HarvestRecordCorrectionSnapshot(
            Id,
            trimmedReason,
            oldScalars,
            newScalars,
            addedGrades.AsReadOnly(),
            modifiedGrades.AsReadOnly(),
            removedGrades.AsReadOnly());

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
        }

        return Result.Success(totalHarvestedQuantity);
    }

    private static Result ValidateBreakdowns(
        CropSeason season,
        Guid zoneId,
        List<(HarvestGrade Grade, decimal Quantity)> breakdowns,
        decimal totalHarvestedQuantity,
        decimal? discardedQuantity,
        List<HarvestGradeQuantity>? existingGrades = null)
    {
        if (breakdowns.Count > 0)
        {
            if (season.Zone is null)
            {
                return Result.Failure(HarvestRecordErrors.ZoneContextRequired);
            }

            if (season.Zone.Id != zoneId)
            {
                return Result.Failure(HarvestRecordErrors.ZoneMismatchCropSeason);
            }
        }

        var existingGradeIds = existingGrades?.Select(line => line.HarvestGradeId).ToHashSet();
        var quantities = new List<decimal>(breakdowns.Count);
        foreach (var (grade, quantity) in breakdowns)
        {
            if (quantity <= 0m)
            {
                return Result.Failure(HarvestRecordErrors.GradeQuantityMustBePositive);
            }

            if (!HarvestMassUnit.HasValidScale(quantity, 4))
            {
                return Result.Failure(HarvestRecordErrors.GradeQuantityScaleExceeded);
            }

            if (quantity > HarvestMassUnit.MaxAllowedQuantity)
            {
                return Result.Failure(HarvestRecordErrors.GradeQuantityExceedsAllowedRange);
            }

            if (grade.MemberOrchardId != season.Zone!.MemberOrchardId)
            {
                return Result.Failure(HarvestRecordErrors.GradeCrossOrchardNotAllowed);
            }

            if (grade.VarietyId != season.VarietyId)
            {
                return Result.Failure(HarvestRecordErrors.GradeVarietyMismatch);
            }

            if (existingGradeIds?.Contains(grade.Id) != true && grade.Status != HarvestGradeStatus.Active)
            {
                return Result.Failure(HarvestRecordErrors.RetiredGradeNotAllowedForNewSelection);
            }

            quantities.Add(quantity);
        }

        var sum = HarvestMassUnit.CalculateSafeTotal(quantities, discardedQuantity);
        if (sum.IsFailure)
        {
            return sum;
        }

        return sum.Value > totalHarvestedQuantity
            ? Result.Failure(HarvestRecordErrors.ExceedsTotalHarvested)
            : Result.Success();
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

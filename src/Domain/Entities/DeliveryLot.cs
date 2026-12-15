using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

public sealed class DeliveryLot : BaseAuditableEntity
{
    private DeliveryLot()
    {
    }

    private DeliveryLot(
        Guid id,
        string lotCode,
        Guid memberOrchardId,
        Guid supplyRequestItemId,
        Guid cropSeasonId,
        Guid zoneId,
        Guid? harvestRecordId,
        Guid? supplementaryRequestId,
        DateOnly deliveryDate,
        decimal deliveredQuantity,
        DateTimeOffset deliveredAt,
        string deliveryInformation,
        DeliveryLotStatus status,
        decimal? acceptedQuantity,
        decimal? rejectedQuantity,
        string? qualityResult,
        string? grade,
        string? rejectionReason,
        DateTimeOffset? inspectedAt,
        Guid? inspectedBy)
        : base(id)
    {
        LotCode = lotCode;
        MemberOrchardId = memberOrchardId;
        SupplyRequestItemId = supplyRequestItemId;
        CropSeasonId = cropSeasonId;
        ZoneId = zoneId;
        HarvestRecordId = harvestRecordId;
        SupplementaryRequestId = supplementaryRequestId;
        DeliveryDate = deliveryDate;
        DeliveredQuantity = deliveredQuantity;
        DeliveredAt = deliveredAt;
        DeliveryInformation = deliveryInformation;
        Status = status;
        AcceptedQuantity = acceptedQuantity;
        RejectedQuantity = rejectedQuantity;
        QualityResult = qualityResult;
        Grade = grade;
        RejectionReason = rejectionReason;
        InspectedAt = inspectedAt;
        InspectedBy = inspectedBy;
    }

    public byte[] RowVersion { get; private set; } = [];

    public string LotCode { get; private set; } = string.Empty;

    public Guid MemberOrchardId { get; private set; }

    public Guid SupplyRequestItemId { get; private set; }

    public Guid CropSeasonId { get; private set; }

    public Guid ZoneId { get; private set; }

    public Guid? HarvestRecordId { get; private set; }

    public Guid? SupplementaryRequestId { get; private set; }

    public DateOnly DeliveryDate { get; private set; }

    public decimal DeliveredQuantity { get; private set; }

    public DateTimeOffset DeliveredAt { get; private set; }

    public string DeliveryInformation { get; private set; } = string.Empty;

    public DeliveryLotStatus Status { get; private set; }

    public decimal? AcceptedQuantity { get; private set; }

    public decimal? RejectedQuantity { get; private set; }

    public string? QualityResult { get; private set; }

    public string? Grade { get; private set; }

    public string? RejectionReason { get; private set; }

    public DateTimeOffset? InspectedAt { get; private set; }

    public Guid? InspectedBy { get; private set; }

    public const int MaxDeliveryTripReferenceLength = 50;

    public const int MaxCancellationReasonLength = 500;

    // GBR-129: optional reference shared by lots delivered in the same trip.
    public string? DeliveryTripReference { get; private set; }

    public string? CancellationReason { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public MemberOrchard? MemberOrchard { get; private set; }

    public SupplyRequestItem? SupplyRequestItem { get; private set; }

    public CropSeason? CropSeason { get; private set; }

    public Zone? Zone { get; private set; }

    public HarvestRecord? HarvestRecord { get; private set; }

    public SupplementaryRequest? SupplementaryRequest { get; private set; }

    // GBR-133 (AMENDMENT-v0.6 §4, F1): harvests are kept in kg, so the lot is converted through the item's mass unit and, together with
    // the other non-cancelled lots of the same harvest (any contract), may not exceed the harvested total. Exact comparison, no rounding.
    public static Result CheckHarvestRemaining(decimal harvestTotalKg, string? itemUnitCode, decimal deliveredQuantity, decimal usedKgByOtherLots)
    {
        var factor = HarvestMassUnit.GetConversionFactor(itemUnitCode);
        if (factor is null)
        {
            return Result.Failure(DeliveryLotErrors.HarvestUnitMismatch);
        }
        return usedKgByOtherLots + deliveredQuantity * factor.Value <= harvestTotalKg
            ? Result.Success()
            : Result.Failure(DeliveryLotErrors.ExceedsHarvestRemaining);
    }

    public static Result<DeliveryLot> Create(
        string lotCode,
        Guid memberOrchardId,
        Guid supplyRequestItemId,
        Guid cropSeasonId,
        Guid zoneId,
        DateOnly deliveryDate,
        decimal deliveredQuantity,
        DateTimeOffset deliveredAt,
        CropSeason cropSeason,
        Zone zone,
        OutputContract outputContract,
        SupplyRequestItem supplyRequestItem,
        ContractItem contractItem,
        string deliveryInformation,
        ContractAllocation? contractAllocation = null,
        Guid? supplementaryRequestId = null,
        SupplementaryRequest? supplementaryRequest = null,
        Guid? harvestRecordId = null,
        HarvestRecord? harvestRecord = null,
        Guid? id = null,
        string? deliveryTripReference = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lotCode);

        var checkedInput = ValidateDeliveryInput(deliveredQuantity, deliveryInformation, deliveryTripReference);
        if (checkedInput.IsFailure)
        {
            return Result.Failure<DeliveryLot>(checkedInput.Error);
        }

        if (cropSeason is null || zone is null || outputContract is null || supplyRequestItem is null || contractItem is null)
        {
            return Result.Failure<DeliveryLot>(DeliveryLotErrors.ContextResolutionFailed);
        }

        if (cropSeason.Id != cropSeasonId || zone.Id != zoneId || supplyRequestItem.Id != supplyRequestItemId)
        {
            return Result.Failure<DeliveryLot>(DeliveryLotErrors.ContextResolutionFailed);
        }

        if (contractItem.Id != supplyRequestItem.ContractItemId || contractItem.OutputContractId != outputContract.Id)
        {
            return Result.Failure<DeliveryLot>(DeliveryLotErrors.ContextResolutionFailed);
        }

        if (cropSeason.ZoneId != zoneId || zone.MemberOrchardId != memberOrchardId)
        {
            return Result.Failure<DeliveryLot>(DeliveryLotErrors.OriginOrchardMismatch);
        }

        if (outputContract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<DeliveryLot>(OutputContract.NotOpenError(outputContract.Status));
        }

        if (harvestRecordId.HasValue)
        {
            if (harvestRecord is null || harvestRecord.Id != harvestRecordId.Value)
            {
                return Result.Failure<DeliveryLot>(DeliveryLotErrors.ContextResolutionFailed);
            }

            if (harvestRecord.CropSeasonId != cropSeasonId || harvestRecord.ZoneId != zoneId)
            {
                return Result.Failure<DeliveryLot>(DeliveryLotErrors.HarvestRecordMismatch);
            }
        }

        bool hasValidAllocation = false;
        if (contractAllocation is not null)
        {
            if (contractAllocation.MemberOrchardId != memberOrchardId ||
                contractAllocation.SupplyRequestItemId != supplyRequestItemId)
            {
                return Result.Failure<DeliveryLot>(DeliveryLotErrors.ContextResolutionFailed);
            }

            hasValidAllocation = contractAllocation.AllocatedQuantity > 0;
        }

        bool hasValidSupplementary = false;
        if (supplementaryRequestId.HasValue)
        {
            if (supplementaryRequest is null || supplementaryRequest.Id != supplementaryRequestId.Value)
            {
                return Result.Failure<DeliveryLot>(DeliveryLotErrors.ContextResolutionFailed);
            }

            if (supplementaryRequest.MemberOrchardId != memberOrchardId ||
                supplementaryRequest.ContractItemId != contractItem.Id ||
                supplementaryRequest.Status != SupplementaryRequestStatus.Open)
            {
                return Result.Failure<DeliveryLot>(DeliveryLotErrors.SupplementaryRequestMismatch);
            }

            hasValidSupplementary = true;
        }

        if (!hasValidAllocation && !hasValidSupplementary)
        {
            return Result.Failure<DeliveryLot>(DeliveryLotErrors.OrchardNotEligibleForDelivery);
        }

        var lot = new DeliveryLot(
            id ?? Guid.NewGuid(),
            lotCode.Trim(),
            memberOrchardId,
            supplyRequestItemId,
            cropSeasonId,
            zoneId,
            harvestRecordId,
            supplementaryRequestId,
            deliveryDate,
            deliveredQuantity,
            deliveredAt,
            deliveryInformation.Trim(),
            DeliveryLotStatus.Delivered,
            null,
            null,
            null,
            null,
            null,
            null,
            null)
        {
            DeliveryTripReference = NormalizeTripReference(deliveryTripReference)
        };

        return Result.Success(lot);
    }

    // H2: quantity that counts toward an orchard's delivered total — pending lots by delivered, inspected by accepted, cancelled not at all.
    public static decimal CountedQuantity(DeliveryLotStatus status, decimal deliveredQuantity, decimal? acceptedQuantity) => status switch
    {
        DeliveryLotStatus.Delivered => deliveredQuantity,
        DeliveryLotStatus.Inspected => acceptedQuantity ?? 0m,
        _ => 0m
    };

    public Result<IReadOnlyList<string>> Update(decimal deliveredQuantity, DateOnly deliveryDate, string deliveryInformation,
        string? deliveryTripReference)
    {
        if (Status != DeliveryLotStatus.Delivered)
        {
            return Result.Failure<IReadOnlyList<string>>(DeliveryLotErrors.NotEditable);
        }

        var checkedInput = ValidateDeliveryInput(deliveredQuantity, deliveryInformation, deliveryTripReference);
        if (checkedInput.IsFailure)
        {
            return Result.Failure<IReadOnlyList<string>>(checkedInput.Error);
        }

        var information = deliveryInformation.Trim();
        var trip = NormalizeTripReference(deliveryTripReference);
        var changed = new List<string>();
        if (deliveredQuantity != DeliveredQuantity)
        {
            changed.Add(nameof(DeliveredQuantity));
        }
        if (deliveryDate != DeliveryDate)
        {
            changed.Add(nameof(DeliveryDate));
        }
        if (information != DeliveryInformation)
        {
            changed.Add(nameof(DeliveryInformation));
        }
        if (trip != DeliveryTripReference)
        {
            changed.Add(nameof(DeliveryTripReference));
        }
        if (changed.Count == 0)
        {
            return Result.Failure<IReadOnlyList<string>>(DeliveryLotErrors.NoChanges);
        }

        DeliveredQuantity = deliveredQuantity;
        DeliveryDate = deliveryDate;
        DeliveryInformation = information;
        DeliveryTripReference = trip;
        return Result.Success<IReadOnlyList<string>>(changed);
    }

    public Result Cancel(string reason, DateTimeOffset cancelledAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (Status != DeliveryLotStatus.Delivered)
        {
            return Result.Failure(DeliveryLotErrors.NotEditable);
        }

        Status = DeliveryLotStatus.Cancelled;
        CancellationReason = reason.Trim();
        CancelledAt = cancelledAt;
        return Result.Success();
    }

    private static Result ValidateDeliveryInput(decimal deliveredQuantity, string deliveryInformation, string? deliveryTripReference)
    {
        if (string.IsNullOrWhiteSpace(deliveryInformation))
        {
            return Result.Failure(DeliveryLotErrors.DeliveryInformationRequired);
        }

        if (deliveryInformation.Length > 1000)
        {
            return Result.Failure(DeliveryLotErrors.DeliveryInformationTooLong);
        }

        if (NormalizeTripReference(deliveryTripReference)?.Length > MaxDeliveryTripReferenceLength)
        {
            return Result.Failure(DeliveryLotErrors.DeliveryTripReferenceTooLong);
        }

        const decimal MaxDecimal184 = 99_999_999_999_999.9999m;

        if (deliveredQuantity <= 0)
        {
            return Result.Failure(DeliveryLotErrors.DeliveredQuantityMustBePositive);
        }

        if (deliveredQuantity > MaxDecimal184 || decimal.Round(deliveredQuantity, 4) != deliveredQuantity)
        {
            return Result.Failure(DeliveryLotErrors.MassConservationViolation);
        }

        return Result.Success();
    }

    // GBR-126: the cooperative corrects an inspection result while the contract is open; the previous result goes to history.
    public Result<IReadOnlyList<string>> CorrectInspection(
        decimal acceptedQuantity,
        decimal rejectedQuantity,
        string qualityResult,
        DateTimeOffset correctedAt,
        Guid correctedBy,
        string? grade = null,
        string? rejectionReason = null)
    {
        if (Status != DeliveryLotStatus.Inspected)
        {
            return Result.Failure<IReadOnlyList<string>>(DeliveryLotErrors.NotInspected);
        }

        var valid = ValidateInspectionPayload(acceptedQuantity, rejectedQuantity, qualityResult, rejectionReason);
        if (valid.IsFailure)
        {
            return Result.Failure<IReadOnlyList<string>>(valid.Error);
        }

        var quality = qualityResult.Trim();
        var newGrade = string.IsNullOrWhiteSpace(grade) ? null : grade.Trim();
        var newReason = string.IsNullOrWhiteSpace(rejectionReason) ? null : rejectionReason.Trim();
        var changed = new List<string>();
        if (acceptedQuantity != AcceptedQuantity)
        {
            changed.Add(nameof(AcceptedQuantity));
        }
        if (rejectedQuantity != RejectedQuantity)
        {
            changed.Add(nameof(RejectedQuantity));
        }
        if (quality != QualityResult)
        {
            changed.Add(nameof(QualityResult));
        }
        if (newGrade != Grade)
        {
            changed.Add(nameof(Grade));
        }
        if (newReason != RejectionReason)
        {
            changed.Add(nameof(RejectionReason));
        }
        if (changed.Count == 0)
        {
            return Result.Failure<IReadOnlyList<string>>(DeliveryLotErrors.NoChanges);
        }

        AcceptedQuantity = acceptedQuantity;
        RejectedQuantity = rejectedQuantity;
        QualityResult = quality;
        Grade = newGrade;
        RejectionReason = newReason;
        InspectedAt = correctedAt;
        InspectedBy = correctedBy;
        return Result.Success<IReadOnlyList<string>>(changed);
    }

    private Result ValidateInspectionPayload(decimal acceptedQuantity, decimal rejectedQuantity, string qualityResult, string? rejectionReason)
    {
        if (string.IsNullOrWhiteSpace(qualityResult))
        {
            return Result.Failure(DeliveryLotErrors.QualityResultRequired);
        }

        const decimal MaxDecimal184 = 99_999_999_999_999.9999m;

        if (acceptedQuantity < 0 || acceptedQuantity > MaxDecimal184 ||
            rejectedQuantity < 0 || rejectedQuantity > MaxDecimal184)
        {
            return Result.Failure(DeliveryLotErrors.MassConservationViolation);
        }

        if (decimal.Round(acceptedQuantity, 4) != acceptedQuantity ||
            decimal.Round(rejectedQuantity, 4) != rejectedQuantity)
        {
            return Result.Failure(DeliveryLotErrors.MassConservationViolation);
        }

        if (acceptedQuantity + rejectedQuantity != DeliveredQuantity)
        {
            return Result.Failure(DeliveryLotErrors.MassConservationViolation);
        }

        if (rejectedQuantity > 0 && string.IsNullOrWhiteSpace(rejectionReason))
        {
            return Result.Failure(DeliveryLotErrors.RejectionReasonRequired);
        }

        return Result.Success();
    }

    public Result ValidateInspection(decimal acceptedQuantity, decimal rejectedQuantity, string qualityResult,
        string? rejectionReason)
    {
        if (Status != DeliveryLotStatus.Delivered)
        {
            return Result.Failure(DeliveryLotErrors.InvalidStatusForInspection);
        }

        return ValidateInspectionPayload(acceptedQuantity, rejectedQuantity, qualityResult, rejectionReason);
    }

    private static string? NormalizeTripReference(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public Result Inspect(
        decimal acceptedQuantity,
        decimal rejectedQuantity,
        string qualityResult,
        DateTimeOffset inspectedAt,
        Guid inspectedBy,
        string? grade = null,
        string? rejectionReason = null)
    {
        var valid = ValidateInspection(acceptedQuantity, rejectedQuantity, qualityResult, rejectionReason);
        if (valid.IsFailure)
        {
            return valid;
        }

        Status = DeliveryLotStatus.Inspected;
        AcceptedQuantity = acceptedQuantity;
        RejectedQuantity = rejectedQuantity;
        QualityResult = qualityResult.Trim();
        Grade = string.IsNullOrWhiteSpace(grade) ? null : grade.Trim();
        RejectionReason = string.IsNullOrWhiteSpace(rejectionReason) ? null : rejectionReason.Trim();
        InspectedAt = inspectedAt;
        InspectedBy = inspectedBy;

        return Result.Success();
    }
}

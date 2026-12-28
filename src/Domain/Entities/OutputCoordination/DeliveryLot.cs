using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

// AMENDMENT-v0.7 §A3 (GBR-139): how the rejected quantity of an inspected lot is handled.
public sealed record RejectionDisposition(decimal DowngradedQuantity, decimal ReturnedQuantity, decimal DestroyedQuantity, string? DestructionReason);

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

    // AMENDMENT-v0.10 §1 (GBR-124): the prices in force when the orchard recorded the lot; the settlement pays this lot at them.
    public decimal? AgreedMemberPurchasePrice { get; private set; }

    public decimal? AgreedDowngradedPrice { get; private set; }

    public decimal AgreedServiceFeePerUnit { get; private set; }

    // A substandard price set after the delivery counts for a lot that had none when it was inspected.
    public void AgreeDowngradedPrice(decimal? current) => AgreedDowngradedPrice ??= current;

    // AMENDMENT-v0.7 §A2 (GBR-136): weighing at the cooperative and the owner's response.
    public const decimal WeighingNoteThresholdPercent = 5m;
    public const int MaxWeighingNoteLength = 500;
    public const int MaxReceiptDisputeReasonLength = 500;
    public const int MaxDestructionReasonLength = 500;

    public decimal? ReceivedQuantity { get; private set; }

    public DateTimeOffset? ReceivedAt { get; private set; }

    public Guid? ReceivedBy { get; private set; }

    public string? WeighingNote { get; private set; }

    public DateTimeOffset? ReceiptAcknowledgedAt { get; private set; }

    public string? ReceiptDisputeReason { get; private set; }

    public DateTimeOffset? ReceiptDisputedAt { get; private set; }

    // AMENDMENT-v0.7 §A3 (GBR-139). Null on lots inspected before v0.7 and on lots without rejected quantity.
    public decimal? DowngradedQuantity { get; private set; }

    public decimal? ReturnedQuantity { get; private set; }

    public decimal? DestroyedQuantity { get; private set; }

    public string? DestructionReason { get; private set; }

    public decimal? Shrinkage => ReceivedQuantity is null ? null : DeliveredQuantity - ReceivedQuantity.Value;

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

            // AMENDMENT-v0.8 B2: only an accepted allocation lets the orchard deliver.
            hasValidAllocation = contractAllocation.AcceptedQuantity > 0;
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

            if (supplementaryRequest.ResponseStatus != OfferResponseStatus.Accepted)
            {
                return Result.Failure<DeliveryLot>(OfferResponseErrors.SupplementaryNotAccepted);
            }

            hasValidSupplementary = true;
        }

        if (!hasValidAllocation && !hasValidSupplementary)
        {
            if (contractAllocation is { AllocatedQuantity: > 0 })
            {
                return Result.Failure<DeliveryLot>(OfferResponseErrors.AllocationNotAccepted);
            }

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
            DeliveryTripReference = NormalizeTripReference(deliveryTripReference),
            AgreedMemberPurchasePrice = supplyRequestItem.MemberPurchasePrice,
            AgreedDowngradedPrice = supplyRequestItem.DowngradedMemberPrice,
            AgreedServiceFeePerUnit = supplyRequestItem.ServiceFeePerUnit
        };

        return Result.Success(lot);
    }

    // H2 + AMENDMENT-v0.7: quantity that counts toward an orchard's delivered total — declared until weighed, weighed until
    // inspected, accepted once inspected, cancelled not at all.
    public static decimal CountedQuantity(DeliveryLotStatus status, decimal deliveredQuantity, decimal? receivedQuantity,
        decimal? acceptedQuantity) => status switch
    {
        DeliveryLotStatus.Delivered => deliveredQuantity,
        DeliveryLotStatus.Received => receivedQuantity ?? deliveredQuantity,
        DeliveryLotStatus.Inspected => acceptedQuantity ?? 0m,
        _ => 0m
    };

    // GBR-136: the cooperative records the weighed quantity of a lot that arrived.
    public Result Receive(decimal receivedQuantity, string? weighingNote, DateTimeOffset receivedAt, Guid receivedBy)
    {
        if (Status != DeliveryLotStatus.Delivered)
        {
            return Result.Failure(DeliveryLotErrors.NotDelivered);
        }

        var valid = ValidateReceipt(receivedQuantity, weighingNote);
        if (valid.IsFailure)
        {
            return valid;
        }

        Status = DeliveryLotStatus.Received;
        ReceivedQuantity = receivedQuantity;
        WeighingNote = NormalizeText(weighingNote);
        ReceivedAt = receivedAt;
        ReceivedBy = receivedBy;
        return Result.Success();
    }

    // GBR-136: the cooperative corrects the weighing before inspection; the owner's earlier response no longer applies.
    public Result<IReadOnlyList<string>> CorrectReceipt(decimal receivedQuantity, string? weighingNote, DateTimeOffset correctedAt,
        Guid correctedBy)
    {
        if (Status != DeliveryLotStatus.Received)
        {
            return Result.Failure<IReadOnlyList<string>>(DeliveryLotErrors.NotReceived);
        }

        var valid = ValidateReceipt(receivedQuantity, weighingNote);
        if (valid.IsFailure)
        {
            return Result.Failure<IReadOnlyList<string>>(valid.Error);
        }

        var note = NormalizeText(weighingNote);
        var changed = new List<string>();
        if (receivedQuantity != ReceivedQuantity)
        {
            changed.Add(nameof(ReceivedQuantity));
        }
        if (note != WeighingNote)
        {
            changed.Add(nameof(WeighingNote));
        }
        if (changed.Count == 0)
        {
            return Result.Failure<IReadOnlyList<string>>(DeliveryLotErrors.NoChanges);
        }

        ReceivedQuantity = receivedQuantity;
        WeighingNote = note;
        ReceivedAt = correctedAt;
        ReceivedBy = correctedBy;
        ReceiptAcknowledgedAt = null;
        ReceiptDisputeReason = null;
        ReceiptDisputedAt = null;
        return Result.Success<IReadOnlyList<string>>(changed);
    }

    // UC-091 Step 5.1: the owner acknowledges or disputes the weighing; neither is required before inspection.
    public Result RespondToReceipt(bool acknowledge, string? disputeReason, DateTimeOffset respondedAt)
    {
        if (Status != DeliveryLotStatus.Received)
        {
            return Result.Failure(DeliveryLotErrors.NotReceived);
        }

        if (acknowledge)
        {
            ReceiptAcknowledgedAt = respondedAt;
            ReceiptDisputeReason = null;
            ReceiptDisputedAt = null;
            return Result.Success();
        }

        var reason = NormalizeText(disputeReason);
        if (reason is null)
        {
            return Result.Failure(DeliveryLotErrors.ReceiptDisputeReasonRequired);
        }
        if (reason.Length > MaxReceiptDisputeReasonLength)
        {
            return Result.Failure(DeliveryLotErrors.ReceiptTextTooLong);
        }

        ReceiptDisputeReason = reason;
        ReceiptDisputedAt = respondedAt;
        ReceiptAcknowledgedAt = null;
        return Result.Success();
    }

    private Result ValidateReceipt(decimal receivedQuantity, string? weighingNote)
    {
        const decimal MaxDecimal184 = 99_999_999_999_999.9999m;
        if (receivedQuantity <= 0 || receivedQuantity > MaxDecimal184 || decimal.Round(receivedQuantity, 4) != receivedQuantity)
        {
            return Result.Failure(DeliveryLotErrors.ReceivedQuantityInvalid);
        }

        var note = NormalizeText(weighingNote);
        if (note?.Length > MaxWeighingNoteLength)
        {
            return Result.Failure(DeliveryLotErrors.ReceiptTextTooLong);
        }

        var differencePercent = Math.Abs(DeliveredQuantity - receivedQuantity) * 100m / DeliveredQuantity;
        if (differencePercent > WeighingNoteThresholdPercent && note is null)
        {
            return Result.Failure(DeliveryLotErrors.WeighingNoteRequired);
        }

        return Result.Success();
    }

    private static string? NormalizeText(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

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
    // AMENDMENT-v0.7: the mass balance uses the weighed quantity, and a changed rejected quantity needs a disposition. Lots
    // inspected before v0.7 keep an empty disposition while their rejected quantity is unchanged.
    public Result<IReadOnlyList<string>> CorrectInspection(
        decimal acceptedQuantity,
        decimal rejectedQuantity,
        string qualityResult,
        DateTimeOffset correctedAt,
        Guid correctedBy,
        string? grade = null,
        string? rejectionReason = null,
        RejectionDisposition? disposition = null,
        bool itemHasDowngradedPrice = false,
        string? contractGrade = null,
        decimal shippedQuantity = 0m)
    {
        if (Status != DeliveryLotStatus.Inspected)
        {
            return Result.Failure<IReadOnlyList<string>>(DeliveryLotErrors.NotInspected);
        }
        // AMENDMENT-v0.9 §2: what already left for the buyer cannot be taken back by a correction.
        if (acceptedQuantity < shippedQuantity)
        {
            return Result.Failure<IReadOnlyList<string>>(DeliveryLotErrors.AcceptedBelowShipped);
        }

        var legacyKept = disposition is null && DowngradedQuantity is null && ReturnedQuantity is null && DestroyedQuantity is null &&
            rejectedQuantity == RejectedQuantity;
        var valid = ValidateInspectionPayload(acceptedQuantity, rejectedQuantity, qualityResult, rejectionReason);
        if (valid.IsSuccess && !legacyKept)
        {
            valid = ValidateDisposition(rejectedQuantity, disposition, itemHasDowngradedPrice);
        }
        if (valid.IsFailure)
        {
            return Result.Failure<IReadOnlyList<string>>(valid.Error);
        }

        var quality = qualityResult.Trim();
        var newGrade = NormalizeText(grade) ?? NormalizeText(contractGrade) ?? Grade;
        var newReason = NormalizeText(rejectionReason);
        var kept = rejectedQuantity > 0m && !legacyKept ? disposition : null;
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
        if (!legacyKept && (kept?.DowngradedQuantity != DowngradedQuantity || kept?.ReturnedQuantity != ReturnedQuantity ||
            kept?.DestroyedQuantity != DestroyedQuantity || NormalizeText(kept?.DestructionReason) != DestructionReason))
        {
            changed.Add("RejectionDisposition");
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
        if (!legacyKept)
        {
            ApplyDisposition(kept);
        }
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

        // GBR-137: accepted plus rejected equals the weighed quantity; shrinkage is never recorded as rejected.
        if (acceptedQuantity + rejectedQuantity != (ReceivedQuantity ?? DeliveredQuantity))
        {
            return Result.Failure(DeliveryLotErrors.MassConservationViolation);
        }

        if (rejectedQuantity > 0 && string.IsNullOrWhiteSpace(rejectionReason))
        {
            return Result.Failure(DeliveryLotErrors.RejectionReasonRequired);
        }

        return Result.Success();
    }

    // GBR-139: every rejected kilogram is bought at the substandard price, returned to the orchard or destroyed with a reason.
    private static Result ValidateDisposition(decimal rejectedQuantity, RejectionDisposition? disposition, bool itemHasDowngradedPrice)
    {
        if (rejectedQuantity == 0m)
        {
            return Result.Success();
        }

        if (disposition is null || disposition.DowngradedQuantity < 0m || disposition.ReturnedQuantity < 0m || disposition.DestroyedQuantity < 0m ||
            decimal.Round(disposition.DowngradedQuantity, 4) != disposition.DowngradedQuantity ||
            decimal.Round(disposition.ReturnedQuantity, 4) != disposition.ReturnedQuantity ||
            decimal.Round(disposition.DestroyedQuantity, 4) != disposition.DestroyedQuantity ||
            disposition.DowngradedQuantity + disposition.ReturnedQuantity + disposition.DestroyedQuantity != rejectedQuantity)
        {
            return Result.Failure(DeliveryLotErrors.RejectionDispositionRequired);
        }

        if (disposition.DowngradedQuantity > 0m && !itemHasDowngradedPrice)
        {
            return Result.Failure(DeliveryLotErrors.DowngradedPriceMissing);
        }

        var reason = NormalizeText(disposition.DestructionReason);
        if (disposition.DestroyedQuantity > 0m && reason is null)
        {
            return Result.Failure(DeliveryLotErrors.DestructionReasonRequired);
        }
        if (reason?.Length > MaxDestructionReasonLength)
        {
            return Result.Failure(DeliveryLotErrors.ReceiptTextTooLong);
        }

        return Result.Success();
    }

    private void ApplyDisposition(RejectionDisposition? disposition)
    {
        DowngradedQuantity = disposition?.DowngradedQuantity;
        ReturnedQuantity = disposition?.ReturnedQuantity;
        DestroyedQuantity = disposition?.DestroyedQuantity;
        DestructionReason = disposition is { DestroyedQuantity: > 0m } ? NormalizeText(disposition.DestructionReason) : null;
    }

    public Result ValidateInspection(decimal acceptedQuantity, decimal rejectedQuantity, string qualityResult,
        string? rejectionReason, RejectionDisposition? disposition = null, bool itemHasDowngradedPrice = false)
    {
        if (Status != DeliveryLotStatus.Received)
        {
            return Result.Failure(DeliveryLotErrors.InvalidStatusForInspection);
        }

        var valid = ValidateInspectionPayload(acceptedQuantity, rejectedQuantity, qualityResult, rejectionReason);
        return valid.IsFailure ? valid : ValidateDisposition(rejectedQuantity, disposition, itemHasDowngradedPrice);
    }

    private static string? NormalizeTripReference(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public Result Inspect(
        decimal acceptedQuantity,
        decimal rejectedQuantity,
        string qualityResult,
        DateTimeOffset inspectedAt,
        Guid inspectedBy,
        string? grade = null,
        string? rejectionReason = null,
        RejectionDisposition? disposition = null,
        bool itemHasDowngradedPrice = false,
        string? contractGrade = null)
    {
        var valid = ValidateInspection(acceptedQuantity, rejectedQuantity, qualityResult, rejectionReason, disposition, itemHasDowngradedPrice);
        if (valid.IsFailure)
        {
            return valid;
        }

        Status = DeliveryLotStatus.Inspected;
        AcceptedQuantity = acceptedQuantity;
        RejectedQuantity = rejectedQuantity;
        QualityResult = qualityResult.Trim();
        // F1 (a): the accepted quantity is the contract item's grade unless the caller names one.
        Grade = NormalizeText(grade) ?? NormalizeText(contractGrade);
        RejectionReason = NormalizeText(rejectionReason);
        ApplyDisposition(rejectedQuantity > 0m ? disposition : null);
        InspectedAt = inspectedAt;
        InspectedBy = inspectedBy;

        return Result.Success();
    }
}

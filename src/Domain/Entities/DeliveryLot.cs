using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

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

    public MemberOrchard? MemberOrchard { get; private set; }

    public SupplyRequestItem? SupplyRequestItem { get; private set; }

    public CropSeason? CropSeason { get; private set; }

    public Zone? Zone { get; private set; }

    public HarvestRecord? HarvestRecord { get; private set; }

    public SupplementaryRequest? SupplementaryRequest { get; private set; }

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
        Guid? id = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lotCode);

        if (string.IsNullOrWhiteSpace(deliveryInformation))
        {
            return Result.Failure<DeliveryLot>(DeliveryLotErrors.DeliveryInformationRequired);
        }

        if (deliveryInformation.Length > 1000)
        {
            return Result.Failure<DeliveryLot>(DeliveryLotErrors.DeliveryInformationTooLong);
        }

        const decimal MaxDecimal184 = 99_999_999_999_999.9999m;

        if (deliveredQuantity <= 0)
        {
            return Result.Failure<DeliveryLot>(DeliveryLotErrors.DeliveredQuantityMustBePositive);
        }

        if (deliveredQuantity > MaxDecimal184 || decimal.Round(deliveredQuantity, 4) != deliveredQuantity)
        {
            return Result.Failure<DeliveryLot>(DeliveryLotErrors.MassConservationViolation);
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

        if (outputContract.Status == OutputContractStatus.Completed)
        {
            return Result.Failure<DeliveryLot>(OutputContractErrors.ContractAlreadyCompleted);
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
            null);

        return Result.Success(lot);
    }

    public Result Inspect(
        decimal acceptedQuantity,
        decimal rejectedQuantity,
        string qualityResult,
        DateTimeOffset inspectedAt,
        Guid inspectedBy,
        string? grade = null,
        string? rejectionReason = null)
    {
        var validation = ValidateInspection(acceptedQuantity, rejectedQuantity, qualityResult, rejectionReason);
        if (validation.IsFailure)
        {
            return validation;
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

    public Result ValidateInspection(decimal acceptedQuantity, decimal rejectedQuantity, string qualityResult,
        string? rejectionReason)
    {
        if (Status != DeliveryLotStatus.Delivered)
        {
            return Result.Failure(DeliveryLotErrors.InvalidStatusForInspection);
        }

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
}

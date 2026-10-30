using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class SupplementaryRequest : BaseAuditableEntity
{
    private readonly List<DeliveryLot> _deliveryLots = [];

    private SupplementaryRequest()
    {
    }

    private SupplementaryRequest(
        Guid id,
        Guid contractItemId,
        Guid memberOrchardId,
        decimal additionalQuantity,
        DateOnly requestDate,
        DateOnly deliveryDeadline,
        SupplementaryRequestStatus status,
        string? notes)
        : base(id)
    {
        ContractItemId = contractItemId;
        MemberOrchardId = memberOrchardId;
        AdditionalQuantity = additionalQuantity;
        RequestDate = requestDate;
        DeliveryDeadline = deliveryDeadline;
        Status = status;
        Notes = notes;
    }

    public Guid ContractItemId { get; private set; }

    public Guid MemberOrchardId { get; private set; }

    public decimal AdditionalQuantity { get; private set; }

    public DateOnly RequestDate { get; private set; }

    public DateOnly DeliveryDeadline { get; private set; }

    public SupplementaryRequestStatus Status { get; private set; }

    public string? Notes { get; private set; }

    public ContractItem? ContractItem { get; private set; }

    public MemberOrchard? MemberOrchard { get; private set; }

    public IReadOnlyCollection<DeliveryLot> DeliveryLots => _deliveryLots.AsReadOnly();

    public static Result<SupplementaryRequest> Create(
        Guid contractItemId,
        Guid memberOrchardId,
        decimal additionalQuantity,
        DateOnly requestDate,
        DateOnly deliveryDeadline,
        decimal acceptedQuantitySoFar,
        decimal requiredQuantity,
        string? notes = null,
        Guid? id = null)
    {
        if (additionalQuantity <= 0)
        {
            return Result.Failure<SupplementaryRequest>(SupplementaryRequestErrors.AdditionalQuantityMustBePositive);
        }

        if (acceptedQuantitySoFar >= requiredQuantity)
        {
            return Result.Failure<SupplementaryRequest>(SupplementaryRequestErrors.ShortageConditionNotMet);
        }

        var request = new SupplementaryRequest(
            id ?? Guid.NewGuid(),
            contractItemId,
            memberOrchardId,
            additionalQuantity,
            requestDate,
            deliveryDeadline,
            SupplementaryRequestStatus.Open,
            string.IsNullOrWhiteSpace(notes) ? null : notes.Trim());

        return Result.Success(request);
    }
}

using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class SupplyRequestItem : BaseAuditableEntity
{
    private readonly List<OutputCommitment> _commitments = [];
    private readonly List<ContractAllocation> _allocations = [];
    private readonly List<DeliveryLot> _deliveryLots = [];

    private SupplyRequestItem()
    {
    }

    private SupplyRequestItem(
        Guid id,
        Guid orchardSupplyRequestId,
        Guid contractItemId,
        decimal quantityNeeded,
        string qualityCriteria,
        DateOnly responseDeadline,
        DateOnly deliveryDeadline)
        : base(id)
    {
        OrchardSupplyRequestId = orchardSupplyRequestId;
        ContractItemId = contractItemId;
        QuantityNeeded = quantityNeeded;
        QualityCriteria = qualityCriteria;
        ResponseDeadline = responseDeadline;
        DeliveryDeadline = deliveryDeadline;
    }

    public Guid OrchardSupplyRequestId { get; private set; }

    public Guid ContractItemId { get; private set; }

    public decimal QuantityNeeded { get; private set; }

    public string QualityCriteria { get; private set; } = string.Empty;

    public DateOnly ResponseDeadline { get; private set; }

    public DateOnly DeliveryDeadline { get; private set; }

    public OrchardSupplyRequest? OrchardSupplyRequest { get; private set; }

    public ContractItem? ContractItem { get; private set; }

    public IReadOnlyCollection<OutputCommitment> OutputCommitments => _commitments.AsReadOnly();

    public IReadOnlyCollection<ContractAllocation> ContractAllocations => _allocations.AsReadOnly();

    public IReadOnlyCollection<DeliveryLot> DeliveryLots => _deliveryLots.AsReadOnly();

    internal void ApplyDraftUpdate(Guid contractItemId, decimal quantityNeeded, string qualityCriteria,
        DateOnly responseDeadline, DateOnly deliveryDeadline)
    {
        ContractItemId = contractItemId;
        QuantityNeeded = quantityNeeded;
        QualityCriteria = qualityCriteria.Trim();
        ResponseDeadline = responseDeadline;
        DeliveryDeadline = deliveryDeadline;
    }

    public static Result<SupplyRequestItem> Create(
        Guid orchardSupplyRequestId,
        Guid contractItemId,
        decimal quantityNeeded,
        string qualityCriteria,
        DateOnly responseDeadline,
        DateOnly deliveryDeadline,
        Guid? id = null)
    {
        if (quantityNeeded <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantityNeeded), "Quantity needed must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(qualityCriteria))
        {
            return Result.Failure<SupplyRequestItem>(SupplyRequestItemErrors.QualityCriteriaRequired);
        }

        if (responseDeadline > deliveryDeadline)
        {
            return Result.Failure<SupplyRequestItem>(SupplyRequestItemErrors.ResponseDeadlineExceedsDelivery);
        }

        var item = new SupplyRequestItem(
            id ?? Guid.NewGuid(),
            orchardSupplyRequestId,
            contractItemId,
            quantityNeeded,
            qualityCriteria.Trim(),
            responseDeadline,
            deliveryDeadline);

        return Result.Success(item);
    }
}

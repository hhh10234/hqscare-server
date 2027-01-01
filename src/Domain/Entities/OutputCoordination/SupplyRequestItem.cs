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
        DateOnly deliveryDeadline,
        decimal? memberPurchasePrice,
        decimal? downgradedMemberPrice,
        decimal serviceFeePerUnit)
        : base(id)
    {
        OrchardSupplyRequestId = orchardSupplyRequestId;
        ContractItemId = contractItemId;
        QuantityNeeded = quantityNeeded;
        QualityCriteria = qualityCriteria;
        ResponseDeadline = responseDeadline;
        DeliveryDeadline = deliveryDeadline;
        MemberPurchasePrice = memberPurchasePrice;
        DowngradedMemberPrice = downgradedMemberPrice;
        ServiceFeePerUnit = serviceFeePerUnit;
    }

    // GBR-124: price the cooperative pays its members per unit (VND); NULL only for rows created before AMENDMENT-v0.5.
    public const decimal MaxMemberPurchasePrice = 9_999_999_999_999_999.99m;

    public Guid OrchardSupplyRequestId { get; private set; }

    public Guid ContractItemId { get; private set; }

    public decimal QuantityNeeded { get; private set; }

    public string QualityCriteria { get; private set; } = string.Empty;

    public DateOnly ResponseDeadline { get; private set; }

    public DateOnly DeliveryDeadline { get; private set; }

    public decimal? MemberPurchasePrice { get; private set; }

    // AMENDMENT-v0.7 §A4 (CR-05): optional price for rejected fruit the cooperative still buys ("giá mua hàng dưới chuẩn").
    public decimal? DowngradedMemberPrice { get; private set; }

    // AMENDMENT-v0.9 §1 (GBR-150): deducted per sold unit in the member settlement; zero means no fee.
    public decimal ServiceFeePerUnit { get; private set; }

    // GBR-131: starts at 1 and rises when published terms change in a way orchards must accept again (AMENDMENT-v0.6 §1).
    public int TermsVersion { get; private set; } = 1;

    public OrchardSupplyRequest? OrchardSupplyRequest { get; private set; }

    public ContractItem? ContractItem { get; private set; }

    public IReadOnlyCollection<OutputCommitment> OutputCommitments => _commitments.AsReadOnly();

    public IReadOnlyCollection<ContractAllocation> ContractAllocations => _allocations.AsReadOnly();

    public IReadOnlyCollection<DeliveryLot> DeliveryLots => _deliveryLots.AsReadOnly();

    internal void ApplyDraftUpdate(Guid contractItemId, decimal quantityNeeded, string qualityCriteria,
        DateOnly responseDeadline, DateOnly deliveryDeadline, decimal? memberPurchasePrice, decimal? downgradedMemberPrice, decimal serviceFeePerUnit)
    {
        ServiceFeePerUnit = serviceFeePerUnit;
        MemberPurchasePrice = memberPurchasePrice;
        DowngradedMemberPrice = downgradedMemberPrice;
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
        Guid? id = null,
        decimal? memberPurchasePrice = null,
        decimal? downgradedMemberPrice = null,
        decimal serviceFeePerUnit = 0m)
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

        if (memberPurchasePrice.HasValue && !IsValidMemberPurchasePrice(memberPurchasePrice.Value))
        {
            return Result.Failure<SupplyRequestItem>(SupplyRequestItemErrors.MemberPurchasePriceInvalid);
        }

        if (!IsValidDowngradedPrice(downgradedMemberPrice, memberPurchasePrice))
        {
            return Result.Failure<SupplyRequestItem>(SupplyRequestItemErrors.DowngradedPriceInvalid);
        }

        if (!IsValidServiceFee(serviceFeePerUnit, memberPurchasePrice))
        {
            return Result.Failure<SupplyRequestItem>(SupplyRequestItemErrors.ServiceFeeInvalid);
        }

        var item = new SupplyRequestItem(
            id ?? Guid.NewGuid(),
            orchardSupplyRequestId,
            contractItemId,
            quantityNeeded,
            qualityCriteria.Trim(),
            responseDeadline,
            deliveryDeadline,
            memberPurchasePrice,
            downgradedMemberPrice,
            serviceFeePerUnit);

        return Result.Success(item);
    }

    public static bool IsValidMemberPurchasePrice(decimal price) =>
        price > 0 && price <= MaxMemberPurchasePrice && decimal.Round(price, 2) == price;

    // The substandard price is positive, has at most 2 decimals and stays below the member purchase price when both are set.
    public static bool IsValidDowngradedPrice(decimal? downgradedPrice, decimal? memberPurchasePrice) =>
        downgradedPrice is not { } price ||
        price > 0 && IsValidMemberPurchasePrice(price) && (memberPurchasePrice is not { } member || price < member);

    // The fee never exceeds the member purchase price, so a sold unit is never worth less than zero to the orchard.
    public static bool IsValidServiceFee(decimal fee, decimal? memberPurchasePrice) =>
        fee == 0m || fee > 0m && decimal.Round(fee, 2) == fee && memberPurchasePrice is { } price && fee <= price;

    internal SupplyRequestItemTerms Terms => new(ResponseDeadline, DeliveryDeadline, QuantityNeeded, QualityCriteria, MemberPurchasePrice,
        DowngradedMemberPrice, ServiceFeePerUnit);

    // The terms an orchard accepts when it commits, revises or reconfirms (GBR-132).
    public CommitmentTerms CurrentCommitmentTerms => new(TermsVersion, QualityCriteria, MemberPurchasePrice, ServiceFeePerUnit);

    internal void ApplyPublishedChange(SupplyRequestItemTerms terms, int termsVersion)
    {
        TermsVersion = termsVersion;
        ResponseDeadline = terms.ResponseDeadline;
        DeliveryDeadline = terms.DeliveryDeadline;
        QuantityNeeded = terms.QuantityNeeded;
        QualityCriteria = terms.QualityCriteria;
        MemberPurchasePrice = terms.MemberPurchasePrice;
        DowngradedMemberPrice = terms.DowngradedMemberPrice;
        ServiceFeePerUnit = terms.ServiceFeePerUnit;
        // GBR-131: a higher price or a lower fee keeps the version, so commitments that are up to date follow it at once.
        foreach (var commitment in _commitments)
        {
            commitment.TakeBetterTerms(CurrentCommitmentTerms);
        }
    }
}

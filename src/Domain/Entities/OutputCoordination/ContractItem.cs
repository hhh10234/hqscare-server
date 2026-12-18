using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class ContractItem : BaseAuditableEntity
{
    private readonly List<SupplyRequestItem> _supplyRequestItems = [];
    private readonly List<SupplementaryRequest> _supplementaryRequests = [];

    private ContractItem()
    {
    }

    private ContractItem(
        Guid id,
        Guid outputContractId,
        Guid fruitTypeId,
        Guid unitId,
        string qualityCriteria,
        decimal requiredQuantity,
        decimal agreedUnitPrice,
        DateOnly deliveryDeadline,
        Guid? varietyId,
        string? grade)
        : base(id)
    {
        OutputContractId = outputContractId;
        FruitTypeId = fruitTypeId;
        UnitId = unitId;
        QualityCriteria = qualityCriteria;
        RequiredQuantity = requiredQuantity;
        AgreedUnitPrice = agreedUnitPrice;
        DeliveryDeadline = deliveryDeadline;
        VarietyId = varietyId;
        Grade = grade;
        QuantityDeliveredToBuyer = 0m;
    }

    public Guid OutputContractId { get; private set; }

    public Guid FruitTypeId { get; private set; }

    public Guid? VarietyId { get; private set; }

    public string QualityCriteria { get; private set; } = string.Empty;

    public string? Grade { get; private set; }

    public decimal RequiredQuantity { get; private set; }

    public decimal QuantityDeliveredToBuyer { get; private set; }

    public decimal AgreedUnitPrice { get; private set; }

    public Guid UnitId { get; private set; }

    public DateOnly DeliveryDeadline { get; private set; }

    public OutputContract? OutputContract { get; internal set; }

    public FruitType? FruitType { get; private set; }

    public Variety? Variety { get; private set; }

    public Unit? Unit { get; private set; }

    public IReadOnlyCollection<SupplyRequestItem> SupplyRequestItems => _supplyRequestItems.AsReadOnly();

    public IReadOnlyCollection<SupplementaryRequest> SupplementaryRequests => _supplementaryRequests.AsReadOnly();

    public static Result<ContractItem> Create(
        Guid outputContractId,
        Guid fruitTypeId,
        Guid unitId,
        string qualityCriteria,
        decimal requiredQuantity,
        decimal agreedUnitPrice,
        DateOnly deliveryDeadline,
        Guid? varietyId = null,
        string? grade = null,
        Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(qualityCriteria))
        {
            return Result.Failure<ContractItem>(ContractItemErrors.QualityCriteriaRequired);
        }

        if (requiredQuantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(requiredQuantity), "Required quantity must be greater than zero.");
        }

        if (agreedUnitPrice < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(agreedUnitPrice), "Agreed unit price cannot be negative.");
        }

        var item = new ContractItem(
            id ?? Guid.NewGuid(),
            outputContractId,
            fruitTypeId,
            unitId,
            qualityCriteria.Trim(),
            requiredQuantity,
            agreedUnitPrice,
            deliveryDeadline,
            varietyId,
            string.IsNullOrWhiteSpace(grade) ? null : grade.Trim());

        return Result.Success(item);
    }

    public Result UpdateBuyerDelivery(decimal quantityDeliveredToBuyer, OutputContract? contract = null)
    {
        if (contract is not null && contract.Id != OutputContractId)
        {
            return Result.Failure(OutputContractErrors.NotFound(contract.Id));
        }

        var effectiveContract = contract ?? OutputContract;
        if (effectiveContract is null)
        {
            return Result.Failure(OutputContractErrors.ContractAlreadyCompleted);
        }

        if (effectiveContract.Status != Enums.OutputContractStatus.Open)
        {
            return Result.Failure(OutputContract.NotOpenError(effectiveContract.Status));
        }

        if (OutputContract is not null && OutputContract.Status != Enums.OutputContractStatus.Open)
        {
            return Result.Failure(OutputContract.NotOpenError(OutputContract.Status));
        }

        if (quantityDeliveredToBuyer < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantityDeliveredToBuyer), "Delivered quantity to buyer cannot be negative.");
        }

        QuantityDeliveredToBuyer = quantityDeliveredToBuyer;
        return Result.Success();
    }

    internal bool ChangesIdentity(ContractItemAmendment input) =>
        input.FruitTypeId != FruitTypeId || input.VarietyId != VarietyId || input.UnitId != UnitId;

    internal bool Differs(ContractItemAmendment input) => ChangesIdentity(input) ||
        input.QualityCriteria.Trim() != QualityCriteria || NormalizeGrade(input.Grade) != Grade ||
        input.RequiredQuantity != RequiredQuantity || input.AgreedUnitPrice != AgreedUnitPrice || input.DeliveryDeadline != DeliveryDeadline;

    internal void Apply(ContractItemAmendment input)
    {
        FruitTypeId = input.FruitTypeId;
        VarietyId = input.VarietyId;
        UnitId = input.UnitId;
        QualityCriteria = input.QualityCriteria.Trim();
        Grade = NormalizeGrade(input.Grade);
        RequiredQuantity = input.RequiredQuantity;
        AgreedUnitPrice = input.AgreedUnitPrice;
        DeliveryDeadline = input.DeliveryDeadline;
    }

    private static string? NormalizeGrade(string? grade) => string.IsNullOrWhiteSpace(grade) ? null : grade.Trim();

    internal void ApplyBuyerDelivery(decimal quantityDeliveredToBuyer)
    {
        QuantityDeliveredToBuyer = quantityDeliveredToBuyer;
    }
}

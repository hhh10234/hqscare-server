using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class ContractItem : BaseAuditableEntity
{
    private readonly List<SupplyRequestItem> _supplyRequestItems = [];
    private readonly List<SupplementaryRequest> _supplementaryRequests = [];
    private readonly List<ContractDeliveryTranche> _deliveryTranches = [];

    // AMENDMENT-v0.9 §1 (GBR-147).
    public const decimal MaxTolerancePercent = 20m;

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
        string? grade,
        decimal tolerancePercent)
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
        TolerancePercent = tolerancePercent;
        QuantityDeliveredToBuyer = 0m;
    }

    public Guid OutputContractId { get; private set; }

    public Guid FruitTypeId { get; private set; }

    public Guid? VarietyId { get; private set; }

    public string QualityCriteria { get; private set; } = string.Empty;

    public string? Grade { get; private set; }

    public decimal RequiredQuantity { get; private set; }

    // AMENDMENT-v0.9 §2: shipped minus returned, kept by RecordShipment and RecordReturn.
    public decimal QuantityDeliveredToBuyer { get; private set; }

    public decimal TolerancePercent { get; private set; }

    // GBR-147: the contract can be completed from this net shipped quantity; above the maximum a shipment needs confirmation.
    public decimal MinimumToComplete => RequiredQuantity * (100m - TolerancePercent) / 100m;

    public decimal MaximumWithoutConfirmation => RequiredQuantity * (100m + TolerancePercent) / 100m;

    public decimal AgreedUnitPrice { get; private set; }

    public Guid UnitId { get; private set; }

    public DateOnly DeliveryDeadline { get; private set; }

    public OutputContract? OutputContract { get; internal set; }

    public FruitType? FruitType { get; private set; }

    public Variety? Variety { get; private set; }

    public Unit? Unit { get; private set; }

    public IReadOnlyCollection<SupplyRequestItem> SupplyRequestItems => _supplyRequestItems.AsReadOnly();

    public IReadOnlyCollection<SupplementaryRequest> SupplementaryRequests => _supplementaryRequests.AsReadOnly();

    public IReadOnlyCollection<ContractDeliveryTranche> DeliveryTranches => _deliveryTranches.AsReadOnly();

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
        Guid? id = null,
        decimal tolerancePercent = 0m)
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

        if (tolerancePercent is < 0m or > MaxTolerancePercent || decimal.Round(tolerancePercent, 2) != tolerancePercent)
        {
            throw new ArgumentOutOfRangeException(nameof(tolerancePercent), "Tolerance must be between 0 and 20 percent with at most two decimals.");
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
            string.IsNullOrWhiteSpace(grade) ? null : grade.Trim(),
            tolerancePercent);

        return Result.Success(item);
    }

    internal bool ChangesIdentity(ContractItemAmendment input) =>
        input.FruitTypeId != FruitTypeId || input.VarietyId != VarietyId || input.UnitId != UnitId;

    internal bool Differs(ContractItemAmendment input) => ChangesIdentity(input) ||
        input.QualityCriteria.Trim() != QualityCriteria || NormalizeGrade(input.Grade) != Grade ||
        input.RequiredQuantity != RequiredQuantity || input.AgreedUnitPrice != AgreedUnitPrice || input.DeliveryDeadline != DeliveryDeadline ||
        input.TolerancePercent != TolerancePercent;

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
        TolerancePercent = input.TolerancePercent;
        // AMENDMENT-v0.9 §7 (D14): a schedule that no longer fits the amended item is dropped and has to be entered again.
        if (_deliveryTranches.Count > 0 && (_deliveryTranches.Sum(t => t.Quantity) != RequiredQuantity ||
            _deliveryTranches.Max(t => t.Deadline) > DeliveryDeadline))
        {
            _deliveryTranches.Clear();
        }
    }

    // UC-095, UC-096: only BuyerShipment and BuyerReturn handlers call these, under the contract lock.
    public void RecordShipment(decimal quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        QuantityDeliveredToBuyer += quantity;
    }

    public void RecordReturn(decimal quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quantity, QuantityDeliveredToBuyer);
        QuantityDeliveredToBuyer -= quantity;
    }

    // UC-101, GBR-155: replaces the whole schedule; the net shipped quantity fills the tranches in order.
    public Result ReplaceSchedule(IReadOnlyList<DeliveryTrancheInput> tranches, DateOnly today)
    {
        var current = _deliveryTranches.OrderBy(t => t.Sequence).ToArray();
        var cumulative = 0m;
        for (var i = 0; i < current.Length; i++)
        {
            cumulative += current[i].Quantity;
            if (QuantityDeliveredToBuyer < cumulative)
            {
                break;
            }
            if (i >= tranches.Count || tranches[i].Quantity != current[i].Quantity || tranches[i].Deadline != current[i].Deadline)
            {
                return Result.Failure(ContractItemErrors.TrancheLocked);
            }
        }

        if (tranches.Count > 0)
        {
            if (tranches.Any(t => t.Quantity <= 0m) || tranches.Sum(t => t.Quantity) != RequiredQuantity)
            {
                return Result.Failure(ContractItemErrors.ScheduleQuantityMismatch);
            }
            for (var i = 1; i < tranches.Count; i++)
            {
                if (tranches[i].Deadline <= tranches[i - 1].Deadline)
                {
                    return Result.Failure(ContractItemErrors.ScheduleDeadlineInvalid);
                }
            }
            if (tranches[^1].Deadline > DeliveryDeadline)
            {
                return Result.Failure(ContractItemErrors.ScheduleDeadlineInvalid);
            }
            // A tranche that is already late stays as it is; a new or moved one must still be reachable.
            if (tranches.Where((t, i) => t.Deadline < today && (i >= current.Length || t.Deadline != current[i].Deadline)).Any())
            {
                return Result.Failure(ContractItemErrors.ScheduleDeadlineInPast);
            }
        }

        for (var i = 0; i < tranches.Count; i++)
        {
            if (i < current.Length)
            {
                current[i].Change(tranches[i]);
            }
            else
            {
                _deliveryTranches.Add(new ContractDeliveryTranche(Id, i + 1, tranches[i]));
            }
        }
        foreach (var extra in current.Skip(tranches.Count))
        {
            _deliveryTranches.Remove(extra);
        }
        return Result.Success();
    }

    private static string? NormalizeGrade(string? grade) => string.IsNullOrWhiteSpace(grade) ? null : grade.Trim();
}

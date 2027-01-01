using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

// One lot of a new shipment; Unshipped is the accepted quantity of the lot minus everything already shipped from it, ArrivedOn the first
// day the lot can have been at the cooperative.
public sealed record BuyerShipmentLot(Guid DeliveryLotId, string LotCode, decimal Quantity, decimal Unshipped, DateOnly? ArrivedOn = null);

public sealed record BuyerReturnInput(Guid ShipmentLineId, decimal Quantity);

// AMENDMENT-v0.9 §2, §3 (UC-095, UC-096): goods handed to the buyer, traced to inspected lots, and what the buyer returned.
public sealed class BuyerShipment : BaseAuditableEntity
{
    public const int MaxShipmentCodeLength = 50;
    public const int MaxNoteLength = 500;
    public const int ReturnDays = 30;

    private const decimal MaxQuantity = 99_999_999_999_999.9999m;

    private readonly List<BuyerShipmentLine> _lines = [];
    private readonly List<BuyerReturn> _returns = [];

    private BuyerShipment()
    {
    }

    private BuyerShipment(Guid id, Guid outputContractId, string shipmentCode, DateOnly shipmentDate, string? note)
        : base(id)
    {
        OutputContractId = outputContractId;
        ShipmentCode = shipmentCode;
        ShipmentDate = shipmentDate;
        Note = note;
    }

    public Guid OutputContractId { get; private set; }

    public string ShipmentCode { get; private set; } = string.Empty;

    public DateOnly ShipmentDate { get; private set; }

    public string? Note { get; private set; }

    public OutputContract? OutputContract { get; private set; }

    public IReadOnlyCollection<BuyerShipmentLine> Lines => _lines.AsReadOnly();

    public IReadOnlyCollection<BuyerReturn> Returns => _returns.AsReadOnly();

    public static Result<BuyerShipment> Create(Guid outputContractId, string shipmentCode, DateOnly shipmentDate, string? note,
        IReadOnlyList<BuyerShipmentLot> lots, DateOnly today, Guid? id = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(shipmentCode);
        if (shipmentDate > today)
        {
            return Result.Failure<BuyerShipment>(BuyerShipmentErrors.DateInvalid);
        }
        if (lots.Count == 0 || lots.Select(l => l.DeliveryLotId).Distinct().Count() != lots.Count || lots.Any(l => !IsValidQuantity(l.Quantity)))
        {
            return Result.Failure<BuyerShipment>(BuyerShipmentErrors.LinesInvalid);
        }
        if (lots.FirstOrDefault(l => l.Quantity > l.Unshipped) is { } exceeded)
        {
            return Result.Failure<BuyerShipment>(BuyerShipmentErrors.ExceedsUnshipped(exceeded.LotCode));
        }
        if (lots.Any(l => shipmentDate < l.ArrivedOn))
        {
            return Result.Failure<BuyerShipment>(BuyerShipmentErrors.DateInvalid);
        }

        var shipment = new BuyerShipment(id ?? Guid.NewGuid(), outputContractId, shipmentCode.Trim(), shipmentDate,
            string.IsNullOrWhiteSpace(note) ? null : note.Trim());
        shipment._lines.AddRange(lots.Select(l => new BuyerShipmentLine(shipment.Id, l.DeliveryLotId, l.Quantity)));
        return Result.Success(shipment);
    }

    // GBR-148: endedOn is the Vietnam date the contract was completed or closed short, null while it is open.
    public Result<BuyerReturn> RecordReturn(DateOnly returnDate, BuyerReturnReason reason, string? note, IReadOnlyList<BuyerReturnInput> inputs,
        DateOnly today, DateOnly? endedOn)
    {
        if (endedOn is { } ended && today > ended.AddDays(ReturnDays))
        {
            return Result.Failure<BuyerReturn>(BuyerShipmentErrors.ReturnPeriodEnded);
        }
        if (returnDate > today || returnDate < ShipmentDate)
        {
            return Result.Failure<BuyerReturn>(BuyerShipmentErrors.DateInvalid);
        }
        if (inputs.Count == 0 || inputs.Select(i => i.ShipmentLineId).Distinct().Count() != inputs.Count ||
            inputs.Any(i => !IsValidQuantity(i.Quantity) || !_lines.Any(l => l.Id == i.ShipmentLineId)))
        {
            return Result.Failure<BuyerReturn>(BuyerShipmentErrors.LinesInvalid);
        }
        if (inputs.Any(i => i.Quantity > _lines.Single(l => l.Id == i.ShipmentLineId).Quantity - ReturnedOf(i.ShipmentLineId)))
        {
            return Result.Failure<BuyerReturn>(BuyerShipmentErrors.ReturnExceedsShipped);
        }

        var recorded = new BuyerReturn(Id, returnDate, reason, string.IsNullOrWhiteSpace(note) ? null : note.Trim(), inputs);
        _returns.Add(recorded);
        return Result.Success(recorded);
    }

    public decimal ReturnedOf(Guid shipmentLineId) =>
        _returns.SelectMany(r => r.Lines).Where(l => l.BuyerShipmentLineId == shipmentLineId).Sum(l => l.Quantity);

    private static bool IsValidQuantity(decimal quantity) =>
        quantity is > 0m and <= MaxQuantity && SupplyQuantity.HasValidScale(quantity);
}

public sealed class BuyerShipmentLine : BaseEntity
{
    private BuyerShipmentLine()
    {
    }

    internal BuyerShipmentLine(Guid buyerShipmentId, Guid deliveryLotId, decimal quantity)
        : base(Guid.NewGuid())
    {
        BuyerShipmentId = buyerShipmentId;
        DeliveryLotId = deliveryLotId;
        Quantity = quantity;
    }

    public Guid BuyerShipmentId { get; private set; }

    public Guid DeliveryLotId { get; private set; }

    public decimal Quantity { get; private set; }

    public BuyerShipment? BuyerShipment { get; private set; }

    public DeliveryLot? DeliveryLot { get; private set; }
}

public sealed class BuyerReturn : BaseAuditableEntity
{
    private readonly List<BuyerReturnLine> _lines = [];

    private BuyerReturn()
    {
    }

    internal BuyerReturn(Guid buyerShipmentId, DateOnly returnDate, BuyerReturnReason reasonGroup, string? note, IReadOnlyList<BuyerReturnInput> inputs)
        : base(Guid.NewGuid())
    {
        BuyerShipmentId = buyerShipmentId;
        ReturnDate = returnDate;
        ReasonGroup = reasonGroup;
        Note = note;
        _lines.AddRange(inputs.Select(i => new BuyerReturnLine(Id, i.ShipmentLineId, i.Quantity)));
    }

    public Guid BuyerShipmentId { get; private set; }

    public DateOnly ReturnDate { get; private set; }

    public BuyerReturnReason ReasonGroup { get; private set; }

    public string? Note { get; private set; }

    public BuyerShipment? BuyerShipment { get; private set; }

    public IReadOnlyCollection<BuyerReturnLine> Lines => _lines.AsReadOnly();
}

public sealed class BuyerReturnLine : BaseEntity
{
    private BuyerReturnLine()
    {
    }

    internal BuyerReturnLine(Guid buyerReturnId, Guid buyerShipmentLineId, decimal quantity)
        : base(Guid.NewGuid())
    {
        BuyerReturnId = buyerReturnId;
        BuyerShipmentLineId = buyerShipmentLineId;
        Quantity = quantity;
    }

    public Guid BuyerReturnId { get; private set; }

    public Guid BuyerShipmentLineId { get; private set; }

    public decimal Quantity { get; private set; }

    // D5: the active statement that already counts this return; null means it still has to be settled.
    public Guid? SettlementStatementId { get; private set; }

    public BuyerReturn? BuyerReturn { get; private set; }

    public BuyerShipmentLine? BuyerShipmentLine { get; private set; }

    public void SettleIn(Guid? statementId) => SettlementStatementId = statementId;
}

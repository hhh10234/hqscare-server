using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed record SettlementLineInput(SettlementLineKind Kind, Guid DeliveryLotId, decimal Quantity, decimal UnitPrice)
{
    // Amounts are whole VND, rounded per line so the totals always equal the sum of what the orchard sees.
    public decimal Amount => decimal.Round(Quantity * UnitPrice, 0, MidpointRounding.AwayFromZero);
}

public sealed record InputAdvanceInput(Guid InputHandoverLineId, string Description, decimal Quantity, decimal UnitPrice);

public sealed record ServiceFeeInput(string Description, decimal Quantity, decimal UnitPrice);

public sealed record OtherDeductionInput(string Description, decimal Amount);

// What the system calculated for one orchard (SettlementCalculator); the cooperative only adjusts deductions on top of it.
public sealed record SettlementSource(IReadOnlyList<SettlementLineInput> Lines, IReadOnlyList<ServiceFeeInput> ServiceFees,
    IReadOnlyList<InputAdvanceInput> InputAdvances);

// AMENDMENT-v0.9 §5 (UC-097 to UC-099): what the cooperative owes one orchard for one ended contract.
public sealed class SettlementStatement : BaseAuditableEntity
{
    public const int MaxReasonLength = 500;
    public const int MaxDescriptionLength = 200;
    public const int MaxReferenceLength = 100;
    public const decimal MaxOtherAmount = 9_999_999_999_999m;

    private readonly List<SettlementLine> _lines = [];
    private readonly List<SettlementDeduction> _deductions = [];

    private SettlementStatement()
    {
    }

    private SettlementStatement(Guid id, Guid outputContractId, Guid memberOrchardId, SettlementStatementKind kind)
        : base(id)
    {
        OutputContractId = outputContractId;
        MemberOrchardId = memberOrchardId;
        Kind = kind;
        Status = SettlementStatementStatus.Draft;
    }

    public byte[] RowVersion { get; private set; } = [];

    public Guid OutputContractId { get; private set; }

    public Guid MemberOrchardId { get; private set; }

    public SettlementStatementKind Kind { get; private set; }

    public SettlementStatementStatus Status { get; private set; }

    /// <summary>Assigned when the statement is issued.</summary>
    public string? StatementNumber { get; private set; }

    public decimal SaleAmount { get; private set; }

    public decimal DeductionAmount { get; private set; }

    /// <summary>Sale amount minus deductions, never below zero (GBR-149).</summary>
    public decimal PayableAmount { get; private set; }

    /// <summary>What is left when the deductions are higher than the sale amount; a note only, never carried over.</summary>
    public decimal OutstandingBalance { get; private set; }

    public DateTimeOffset? IssuedAt { get; private set; }

    public DateTimeOffset? RespondedAt { get; private set; }

    public string? DisputeReason { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public string? CancellationReason { get; private set; }

    public DateOnly? PaymentDate { get; private set; }

    public SettlementPaymentMethod? PaymentMethod { get; private set; }

    public string? PaymentReference { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public int ReminderCount { get; private set; }

    public OutputContract? OutputContract { get; private set; }

    public MemberOrchard? MemberOrchard { get; private set; }

    public IReadOnlyCollection<SettlementLine> Lines => _lines.AsReadOnly();

    public IReadOnlyCollection<SettlementDeduction> Deductions => _deductions.AsReadOnly();

    /// <summary>Whether the statement still counts: neither a draft nor cancelled.</summary>
    public bool IsActive => Status is not (SettlementStatementStatus.Draft or SettlementStatementStatus.Cancelled);

    public static SettlementStatement CreateDraft(Guid outputContractId, Guid memberOrchardId, SettlementStatementKind kind, SettlementSource source,
        Guid? id = null)
    {
        var statement = new SettlementStatement(id ?? Guid.NewGuid(), outputContractId, memberOrchardId, kind);
        statement.Apply(source, [], []);
        return statement;
    }

    // Recalculates a draft from the current figures; excluded input lines and other deductions the cooperative entered stay.
    public Result Refresh(SettlementSource source)
    {
        if (Status != SettlementStatementStatus.Draft)
        {
            return Result.Failure(SettlementStatementErrors.InvalidStatus);
        }
        var excluded = _deductions.Where(d => d is { InputHandoverLineId: not null, IsExcluded: true }).Select(d => d.InputHandoverLineId!.Value).ToHashSet();
        var others = _deductions.Where(d => d.Kind == SettlementDeductionKind.Other).Select(d => new OtherDeductionInput(d.Description, d.Amount)).ToArray();
        Apply(source, excluded, others);
        return Result.Success();
    }

    public Result AdjustDeductions(IReadOnlyList<Guid> excludedInputHandoverLineIds, IReadOnlyList<OtherDeductionInput> others)
    {
        if (Status != SettlementStatementStatus.Draft)
        {
            return Result.Failure(SettlementStatementErrors.InvalidStatus);
        }
        var advances = _deductions.Where(d => d.InputHandoverLineId.HasValue).ToArray();
        if (excludedInputHandoverLineIds.Any(id => !advances.Any(a => a.InputHandoverLineId == id)) ||
            others.Any(o => string.IsNullOrWhiteSpace(o.Description) || o.Description.Trim().Length > MaxDescriptionLength ||
                o.Amount <= 0m || o.Amount > MaxOtherAmount || decimal.Round(o.Amount, 0) != o.Amount))
        {
            return Result.Failure(SettlementStatementErrors.DeductionInvalid);
        }
        foreach (var advance in advances)
        {
            advance.Exclude(excludedInputHandoverLineIds.Contains(advance.InputHandoverLineId!.Value));
        }
        _deductions.RemoveAll(d => d.Kind == SettlementDeductionKind.Other);
        _deductions.AddRange(others.Select(o => SettlementDeduction.Other(Id, o)));
        Recalculate();
        return Result.Success();
    }

    /// <summary>Whether the draft still equals what the system would calculate now.</summary>
    public bool Matches(SettlementSource source) =>
        Same(_lines.Select(l => (l.Kind, l.DeliveryLotId, l.Quantity, l.UnitPrice)), source.Lines.Select(l => (l.Kind, l.DeliveryLotId, l.Quantity, l.UnitPrice))) &&
        Same(_deductions.Where(d => d.Kind == SettlementDeductionKind.ServiceFee).Select(d => (d.Description, d.Quantity!.Value, d.UnitPrice!.Value)),
            source.ServiceFees.Select(f => (f.Description, f.Quantity, f.UnitPrice))) &&
        Same(_deductions.Where(d => d.InputHandoverLineId.HasValue).Select(d => (d.InputHandoverLineId!.Value, d.Quantity!.Value, d.UnitPrice!.Value)),
            source.InputAdvances.Select(a => (a.InputHandoverLineId, a.Quantity, a.UnitPrice)));

    public Result Issue(string statementNumber, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(statementNumber);
        if (Status != SettlementStatementStatus.Draft)
        {
            return Result.Failure(SettlementStatementErrors.InvalidStatus);
        }
        StatementNumber = statementNumber;
        Status = SettlementStatementStatus.Issued;
        IssuedAt = now;
        foreach (var deduction in _deductions)
        {
            deduction.Claim();
        }
        return Result.Success();
    }

    public Result Confirm(DateTimeOffset now)
    {
        if (Status != SettlementStatementStatus.Issued)
        {
            return Result.Failure(SettlementStatementErrors.InvalidStatus);
        }
        Status = SettlementStatementStatus.Confirmed;
        RespondedAt = now;
        return Result.Success();
    }

    public Result Dispute(string? reason, DateTimeOffset now)
    {
        if (Status != SettlementStatementStatus.Issued)
        {
            return Result.Failure(SettlementStatementErrors.InvalidStatus);
        }
        if (NormalizeReason(reason) is not { } text)
        {
            return Result.Failure(SettlementStatementErrors.ReasonRequired);
        }
        Status = SettlementStatementStatus.Disputed;
        DisputeReason = text;
        RespondedAt = now;
        return Result.Success();
    }

    // GBR-151 (D6): an issued statement never changes; before payment it is cancelled and issued again.
    public Result Cancel(string? reason, DateTimeOffset now)
    {
        if (Status is not (SettlementStatementStatus.Issued or SettlementStatementStatus.Disputed or SettlementStatementStatus.Confirmed))
        {
            return Result.Failure(SettlementStatementErrors.InvalidStatus);
        }
        if (NormalizeReason(reason) is not { } text)
        {
            return Result.Failure(SettlementStatementErrors.ReasonRequired);
        }
        Status = SettlementStatementStatus.Cancelled;
        CancellationReason = text;
        CancelledAt = now;
        foreach (var deduction in _deductions)
        {
            deduction.Release();
        }
        return Result.Success();
    }

    // UC-099: the money was paid outside the system; the amount is always the payable amount.
    public Result RecordPayment(DateOnly paymentDate, SettlementPaymentMethod method, string? reference, DateOnly issuedOn, DateOnly today, DateTimeOffset now)
    {
        if (Status != SettlementStatementStatus.Confirmed)
        {
            return Result.Failure(SettlementStatementErrors.NotConfirmed);
        }
        var text = reference?.Trim();
        if (paymentDate > today || paymentDate < issuedOn || !Enum.IsDefined(method) || string.IsNullOrEmpty(text) || text.Length > MaxReferenceLength)
        {
            return Result.Failure(SettlementStatementErrors.PaymentInvalid);
        }
        Status = SettlementStatementStatus.Paid;
        PaymentDate = paymentDate;
        PaymentMethod = method;
        PaymentReference = text;
        PaidAt = now;
        return Result.Success();
    }

    public void MarkReminded() => ReminderCount++;

    // D8 (GBR-152): revenue is the sale amount minus the service fee and other deductions. Input advances are left out because the
    // received inputs are already a material cost of the orchard. Those deductions are shared by the sale amount of each season;
    // the last season takes the rounding difference.
    public IReadOnlyList<SettlementRevenue> RevenueBySeason(IReadOnlyDictionary<Guid, Guid> seasonByLot)
    {
        var seasons = _lines.GroupBy(l => seasonByLot[l.DeliveryLotId]).Select(g => (Season: g.Key, Sale: g.Sum(l => l.Amount)))
            .Where(s => s.Sale != 0m).OrderBy(s => s.Season).ToArray();
        var shared = _deductions.Where(d => d.Kind != SettlementDeductionKind.InputAdvance).Sum(d => d.Amount);
        var result = new List<SettlementRevenue>(seasons.Length);
        var left = shared;
        for (var i = 0; i < seasons.Length; i++)
        {
            var part = i == seasons.Length - 1 ? left : decimal.Round(shared * seasons[i].Sale / SaleAmount, 0, MidpointRounding.AwayFromZero);
            left -= part;
            var amount = seasons[i].Sale - part;
            // Other deductions above the sale amount never create negative revenue on an ordinary statement.
            if (amount > 0m || amount < 0m && Kind == SettlementStatementKind.Adjustment)
            {
                result.Add(new SettlementRevenue(seasons[i].Season, amount));
            }
        }
        return result;
    }

    private void Apply(SettlementSource source, HashSet<Guid> excluded, IReadOnlyList<OtherDeductionInput> others)
    {
        _lines.Clear();
        _lines.AddRange(source.Lines.Select(l => new SettlementLine(Id, l)));
        _deductions.Clear();
        _deductions.AddRange(source.InputAdvances.Select(a => SettlementDeduction.InputAdvance(Id, a, excluded.Contains(a.InputHandoverLineId))));
        _deductions.AddRange(source.ServiceFees.Select(f => SettlementDeduction.ServiceFee(Id, f)));
        _deductions.AddRange(others.Select(o => SettlementDeduction.Other(Id, o)));
        Recalculate();
    }

    private void Recalculate()
    {
        SaleAmount = _lines.Sum(l => l.Amount);
        DeductionAmount = _deductions.Where(d => !d.IsExcluded).Sum(d => d.Amount);
        var net = SaleAmount - DeductionAmount;
        PayableAmount = Math.Max(0m, net);
        OutstandingBalance = Math.Max(0m, -net);
    }

    private static string? NormalizeReason(string? reason) =>
        string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > MaxReasonLength ? null : reason.Trim();

    private static bool Same<T>(IEnumerable<T> left, IEnumerable<T> right) => left.ToHashSet().SetEquals(right);
}

public sealed record SettlementRevenue(Guid CropSeasonId, decimal Amount);

public sealed class SettlementLine : BaseEntity
{
    private SettlementLine()
    {
    }

    internal SettlementLine(Guid statementId, SettlementLineInput input)
        : base(Guid.NewGuid())
    {
        SettlementStatementId = statementId;
        Kind = input.Kind;
        DeliveryLotId = input.DeliveryLotId;
        Quantity = input.Quantity;
        UnitPrice = input.UnitPrice;
        Amount = input.Amount;
    }

    public Guid SettlementStatementId { get; private set; }

    public SettlementLineKind Kind { get; private set; }

    public Guid DeliveryLotId { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal Amount { get; private set; }

    public DeliveryLot? DeliveryLot { get; private set; }
}

public sealed class SettlementDeduction : BaseEntity
{
    private SettlementDeduction()
    {
    }

    private SettlementDeduction(Guid statementId, SettlementDeductionKind kind, string description, decimal? quantity, decimal? unitPrice, decimal amount)
        : base(Guid.NewGuid())
    {
        SettlementStatementId = statementId;
        Kind = kind;
        Description = description;
        Quantity = quantity;
        UnitPrice = unitPrice;
        Amount = amount;
    }

    public Guid SettlementStatementId { get; private set; }

    public SettlementDeductionKind Kind { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public decimal? Quantity { get; private set; }

    public decimal? UnitPrice { get; private set; }

    public decimal Amount { get; private set; }

    public Guid? InputHandoverLineId { get; private set; }

    /// <summary>An input advance the cooperative left out, for example because the orchard already paid for it.</summary>
    public bool IsExcluded { get; private set; }

    /// <summary>Set while an active statement deducts the handover line; a unique index allows only one.</summary>
    public Guid? ClaimedInputHandoverLineId { get; private set; }

    internal static SettlementDeduction InputAdvance(Guid statementId, InputAdvanceInput input, bool excluded) =>
        new(statementId, SettlementDeductionKind.InputAdvance, input.Description, input.Quantity, input.UnitPrice, Round(input.Quantity * input.UnitPrice))
        {
            InputHandoverLineId = input.InputHandoverLineId, IsExcluded = excluded
        };

    internal static SettlementDeduction ServiceFee(Guid statementId, ServiceFeeInput input) =>
        new(statementId, SettlementDeductionKind.ServiceFee, input.Description, input.Quantity, input.UnitPrice, Round(input.Quantity * input.UnitPrice));

    internal static SettlementDeduction Other(Guid statementId, OtherDeductionInput input) =>
        new(statementId, SettlementDeductionKind.Other, input.Description.Trim(), null, null, input.Amount);

    internal void Exclude(bool excluded) => IsExcluded = excluded;

    internal void Claim() => ClaimedInputHandoverLineId = IsExcluded ? null : InputHandoverLineId;

    internal void Release() => ClaimedInputHandoverLineId = null;

    private static decimal Round(decimal amount) => decimal.Round(amount, 0, MidpointRounding.AwayFromZero);
}

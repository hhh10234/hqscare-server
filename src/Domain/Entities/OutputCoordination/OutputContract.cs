using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class OutputContract : BaseAuditableEntity
{
    private readonly List<ContractItem> _contractItems = [];
    private readonly List<OrchardSupplyRequest> _supplyRequests = [];

    private OutputContract()
    {
    }

    private OutputContract(
        Guid id,
        string contractCode,
        string buyerName,
        DateOnly signingDate,
        DateOnly expiryDate,
        OutputContractStatus status,
        DateOnly? handoverDate,
        string? finalHandoverDocumentRef,
        string? notes)
        : base(id)
    {
        ContractCode = contractCode;
        BuyerName = buyerName;
        SigningDate = signingDate;
        ExpiryDate = expiryDate;
        Status = status;
        HandoverDate = handoverDate;
        FinalHandoverDocumentRef = finalHandoverDocumentRef;
        Notes = notes;
    }

    public byte[] RowVersion { get; private set; } = [];

    public string ContractCode { get; private set; } = string.Empty;

    public string BuyerName { get; private set; } = string.Empty;

    public DateOnly SigningDate { get; private set; }

    public DateOnly ExpiryDate { get; private set; }

    public OutputContractStatus Status { get; private set; }

    public DateOnly? HandoverDate { get; private set; }

    public string? FinalHandoverDocumentRef { get; private set; }

    public Guid? PrimaryFinalAttachmentId { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public string? ClosureReason { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public string? Notes { get; private set; }

    public const int MaxPenaltyTermsLength = 2000;

    // AMENDMENT-v0.9 §1: kept as text only; the system calculates no penalty.
    public string? PenaltyTerms { get; private set; }

    // The moment a contract that delivered goods ended (GBR-148); null while open or when cancelled.
    public DateTimeOffset? DeliveryEndedAt => Status switch
    {
        OutputContractStatus.Completed => CompletedAt,
        OutputContractStatus.ClosedShort => ClosedAt,
        _ => null
    };

    public IReadOnlyCollection<ContractItem> ContractItems => _contractItems.AsReadOnly();

    public IReadOnlyCollection<OrchardSupplyRequest> OrchardSupplyRequests => _supplyRequests.AsReadOnly();

    public static Result<OutputContract> Create(
        string contractCode,
        string buyerName,
        DateOnly signingDate,
        DateOnly expiryDate,
        string? notes = null,
        Guid? id = null,
        string? penaltyTerms = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contractCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(buyerName);

        if (expiryDate < signingDate)
        {
            return Result.Failure<OutputContract>(OutputContractErrors.ExpiryDatePrecedesSigning);
        }

        var contract = new OutputContract(
            id ?? Guid.NewGuid(),
            contractCode.Trim(),
            buyerName.Trim(),
            signingDate,
            expiryDate,
            OutputContractStatus.Open,
            null,
            null,
            string.IsNullOrWhiteSpace(notes) ? null : notes.Trim())
        {
            PenaltyTerms = string.IsNullOrWhiteSpace(penaltyTerms) ? null : penaltyTerms.Trim()
        };

        return Result.Success(contract);
    }

    public Result<ContractItem> AddItem(
        Guid fruitTypeId,
        Guid unitId,
        string qualityCriteria,
        decimal requiredQuantity,
        decimal agreedUnitPrice,
        DateOnly deliveryDeadline,
        Guid? varietyId = null,
        string? grade = null,
        decimal tolerancePercent = 0m)
    {
        if (Status != OutputContractStatus.Open)
        {
            return Result.Failure<ContractItem>(NotOpenError(Status));
        }

        var itemResult = ContractItem.Create(
            Id,
            fruitTypeId,
            unitId,
            qualityCriteria,
            requiredQuantity,
            agreedUnitPrice,
            deliveryDeadline,
            varietyId,
            grade,
            tolerancePercent: tolerancePercent);

        if (itemResult.IsFailure)
        {
            return itemResult;
        }

        itemResult.Value.OutputContract = this;
        _contractItems.Add(itemResult.Value);
        return itemResult;
    }

    // GBR-32, GBR-147: every item must have a net shipped quantity within tolerance and no lot may still await inspection.
    public Result Complete(
        DateOnly handoverDate,
        string? finalHandoverDocumentRef,
        bool hasPendingLots,
        Guid primaryFinalAttachmentId,
        DateTimeOffset completedAt)
    {
        if (Status != OutputContractStatus.Open)
        {
            return Result.Failure(NotOpenError(Status));
        }

        if (string.IsNullOrWhiteSpace(finalHandoverDocumentRef) || primaryFinalAttachmentId == Guid.Empty)
        {
            return Result.Failure(OutputContractErrors.FinalHandoverDocumentRequired);
        }

        if (hasPendingLots || _contractItems.Count == 0 || _contractItems.Any(i => i.QuantityDeliveredToBuyer < i.MinimumToComplete))
        {
            return Result.Failure(OutputContractErrors.ContractCompletionConditionsNotMet);
        }

        Status = OutputContractStatus.Completed;
        HandoverDate = handoverDate;
        FinalHandoverDocumentRef = finalHandoverDocumentRef.Trim();
        PrimaryFinalAttachmentId = primaryFinalAttachmentId;
        CompletedAt = completedAt;

        return Result.Success();
    }

    // UC-088, GBR-122: amends an open contract. All checks run before any change, so a failure leaves the contract untouched.
    // Items not listed and not removed stay as they are; the contract code is not amendable.
    public Result<ContractAmendmentChanges> Amend(
        string buyerName,
        DateOnly signingDate,
        DateOnly expiryDate,
        string? notes,
        IReadOnlyList<ContractItemAmendment> items,
        IReadOnlyList<Guid> removedItemIds,
        IReadOnlyDictionary<Guid, ContractItemUsage> usage,
        bool hasAppendix,
        string? penaltyTerms = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(buyerName);
        if (Status != OutputContractStatus.Open)
        {
            return Result.Failure<ContractAmendmentChanges>(NotOpenError(Status));
        }

        if (expiryDate < signingDate)
        {
            return Result.Failure<ContractAmendmentChanges>(OutputContractErrors.ExpiryDatePrecedesSigning);
        }

        var existing = _contractItems.ToDictionary(i => i.Id);
        foreach (var id in removedItemIds)
        {
            if (!existing.ContainsKey(id))
            {
                return Result.Failure<ContractAmendmentChanges>(ContractItemErrors.NotFound(id));
            }

            if (usage.TryGetValue(id, out var used) && used.InUse)
            {
                return Result.Failure<ContractAmendmentChanges>(ContractItemErrors.InUse);
            }
        }

        var changed = new List<(ContractItem Item, ContractItemAmendment Input)>();
        foreach (var input in items)
        {
            if (string.IsNullOrWhiteSpace(input.QualityCriteria))
            {
                return Result.Failure<ContractAmendmentChanges>(ContractItemErrors.QualityCriteriaRequired);
            }

            if (input.Id is not { } id)
            {
                continue;
            }

            if (!existing.TryGetValue(id, out var item) || removedItemIds.Contains(id))
            {
                return Result.Failure<ContractAmendmentChanges>(ContractItemErrors.NotFound(id));
            }

            if (!item.Differs(input))
            {
                continue;
            }

            var facts = usage.TryGetValue(id, out var found) ? found : new ContractItemUsage(false, 0m, null);
            // GBR-122: only a changed deadline is compared, so an older request that asks for delivery later never locks the whole item.
            if (facts.InUse && (item.ChangesIdentity(input) || input.DeliveryDeadline != item.DeliveryDeadline &&
                facts.LatestSupplyDeliveryDeadline is { } latest && input.DeliveryDeadline < latest))
            {
                return Result.Failure<ContractAmendmentChanges>(ContractItemErrors.InUse);
            }

            if (input.RequiredQuantity < facts.AcceptedQuantity)
            {
                return Result.Failure<ContractAmendmentChanges>(ContractItemErrors.RequiredBelowAccepted(id, facts.AcceptedQuantity));
            }

            changed.Add((item, input));
        }

        var trimmedBuyer = buyerName.Trim();
        var trimmedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        var trimmedPenalty = string.IsNullOrWhiteSpace(penaltyTerms) ? null : penaltyTerms.Trim();
        var headerChanged = trimmedBuyer != BuyerName || signingDate != SigningDate || expiryDate != ExpiryDate || trimmedNotes != Notes ||
            trimmedPenalty != PenaltyTerms;
        var additions = items.Where(i => i.Id is null).ToList();
        if (!headerChanged && changed.Count == 0 && additions.Count == 0 && removedItemIds.Count == 0 && !hasAppendix)
        {
            return Result.Failure<ContractAmendmentChanges>(OutputContractErrors.NoChanges);
        }

        var preparedAdditions = new List<ContractItem>(additions.Count);
        foreach (var input in additions)
        {
            var created = ContractItem.Create(Id, input.FruitTypeId, input.UnitId, input.QualityCriteria, input.RequiredQuantity,
                input.AgreedUnitPrice, input.DeliveryDeadline, input.VarietyId, input.Grade, tolerancePercent: input.TolerancePercent);
            if (created.IsFailure)
            {
                return Result.Failure<ContractAmendmentChanges>(created.Error);
            }

            preparedAdditions.Add(created.Value);
        }

        foreach (var item in preparedAdditions)
        {
            item.OutputContract = this;
            _contractItems.Add(item);
        }

        foreach (var (item, input) in changed)
        {
            item.Apply(input);
        }

        foreach (var id in removedItemIds)
        {
            _contractItems.Remove(existing[id]);
        }

        BuyerName = trimmedBuyer;
        SigningDate = signingDate;
        ExpiryDate = expiryDate;
        Notes = trimmedNotes;
        PenaltyTerms = trimmedPenalty;
        return Result.Success(new ContractAmendmentChanges(headerChanged, changed.Select(c => c.Item.Id).ToArray(),
            preparedAdditions.Select(item => item.Id).ToArray(), removedItemIds.ToArray()));
    }

    // F1 (AMENDMENT-v0.5 §0): Completed keeps its original code so existing clients are unaffected.
    public static Error NotOpenError(OutputContractStatus status) =>
        status == OutputContractStatus.Completed ? OutputContractErrors.ContractAlreadyCompleted : OutputContractErrors.ContractNotOpen;

    // UC-031 Alt 1.1, GBR-121: ends a contract that cannot be fully fulfilled; the buyer quantity is what the shipments recorded.
    public Result CloseShort(
        DateOnly handoverDate,
        string reason,
        bool hasPendingLots,
        Guid? primaryFinalAttachmentId,
        DateTimeOffset closedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (Status != OutputContractStatus.Open)
        {
            return Result.Failure(NotOpenError(Status));
        }

        if (hasPendingLots)
        {
            return Result.Failure(OutputContractErrors.DeliveryLotAwaitingInspection);
        }

        Status = OutputContractStatus.ClosedShort;
        HandoverDate = handoverDate;
        PrimaryFinalAttachmentId = primaryFinalAttachmentId;
        FinalHandoverDocumentRef = primaryFinalAttachmentId?.ToString("D");
        ClosureReason = reason.Trim();
        ClosedAt = closedAt;
        return Result.Success();
    }

    // UC-031 Alt 1.2, GBR-121: only a contract without delivery lots may be cancelled.
    public Result Cancel(string reason, bool hasDeliveryLots, DateTimeOffset closedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (Status != OutputContractStatus.Open)
        {
            return Result.Failure(NotOpenError(Status));
        }

        if (hasDeliveryLots)
        {
            return Result.Failure(OutputContractErrors.ContractHasDeliveryLots);
        }

        Status = OutputContractStatus.Cancelled;
        ClosureReason = reason.Trim();
        ClosedAt = closedAt;
        return Result.Success();
    }
}

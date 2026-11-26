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

    public string? Notes { get; private set; }

    public IReadOnlyCollection<ContractItem> ContractItems => _contractItems.AsReadOnly();

    public IReadOnlyCollection<OrchardSupplyRequest> OrchardSupplyRequests => _supplyRequests.AsReadOnly();

    public static Result<OutputContract> Create(
        string contractCode,
        string buyerName,
        DateOnly signingDate,
        DateOnly expiryDate,
        string? notes = null,
        Guid? id = null)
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
            string.IsNullOrWhiteSpace(notes) ? null : notes.Trim());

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
        string? grade = null)
    {
        if (Status != OutputContractStatus.Open)
        {
            return Result.Failure<ContractItem>(OutputContractErrors.ContractAlreadyCompleted);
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
            grade);

        if (itemResult.IsFailure)
        {
            return itemResult;
        }

        itemResult.Value.OutputContract = this;
        _contractItems.Add(itemResult.Value);
        return itemResult;
    }

    public Result Complete(
        DateOnly handoverDate,
        string? finalHandoverDocumentRef,
        IDictionary<Guid, decimal> buyerDeliveries,
        IDictionary<Guid, decimal> itemAcceptedTotals,
        bool hasPendingLots,
        Guid primaryFinalAttachmentId,
        DateTimeOffset completedAt)
    {
        if (Status != OutputContractStatus.Open)
        {
            return Result.Failure(OutputContractErrors.ContractAlreadyCompleted);
        }

        if (string.IsNullOrWhiteSpace(finalHandoverDocumentRef) || primaryFinalAttachmentId == Guid.Empty)
        {
            return Result.Failure(OutputContractErrors.FinalHandoverDocumentRequired);
        }

        if (hasPendingLots || _contractItems.Count == 0 || buyerDeliveries.Count != _contractItems.Count)
        {
            return Result.Failure(OutputContractErrors.ContractCompletionConditionsNotMet);
        }

        foreach (var item in _contractItems)
        {
            if (!itemAcceptedTotals.TryGetValue(item.Id, out var accepted) || accepted < item.RequiredQuantity)
            {
                return Result.Failure(OutputContractErrors.ContractCompletionConditionsNotMet);
            }

            if (!buyerDeliveries.TryGetValue(item.Id, out var delivered) || delivered < 0 ||
                delivered > 99_999_999_999_999.9999m || decimal.Round(delivered, 4) != delivered)
            {
                return Result.Failure(OutputContractErrors.ContractCompletionConditionsNotMet);
            }

            if (delivered > accepted)
            {
                return Result.Failure(OutputContractErrors.BuyerDeliveryExceedsAcceptedQuantity);
            }
        }

        foreach (var item in _contractItems)
        {
            var delivered = buyerDeliveries[item.Id];
            item.ApplyBuyerDelivery(delivered);
        }

        Status = OutputContractStatus.Completed;
        HandoverDate = handoverDate;
        FinalHandoverDocumentRef = finalHandoverDocumentRef.Trim();
        PrimaryFinalAttachmentId = primaryFinalAttachmentId;
        CompletedAt = completedAt;

        return Result.Success();
    }
}

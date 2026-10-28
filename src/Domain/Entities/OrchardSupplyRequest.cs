using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class OrchardSupplyRequest : BaseAuditableEntity
{
    private readonly List<SupplyRequestItem> _requestItems = [];

    private OrchardSupplyRequest()
    {
    }

    private OrchardSupplyRequest(
        Guid id,
        Guid outputContractId,
        string requestCode,
        SupplyRequestStatus status,
        DateOnly? publishedDate,
        string? notes)
        : base(id)
    {
        OutputContractId = outputContractId;
        RequestCode = requestCode;
        Status = status;
        PublishedDate = publishedDate;
        Notes = notes;
    }

    public Guid OutputContractId { get; private set; }

    public string RequestCode { get; private set; } = string.Empty;

    public SupplyRequestStatus Status { get; private set; }

    public DateOnly? PublishedDate { get; private set; }

    public string? Notes { get; private set; }

    public OutputContract? OutputContract { get; private set; }

    public IReadOnlyCollection<SupplyRequestItem> SupplyRequestItems => _requestItems.AsReadOnly();

    public static Result<OrchardSupplyRequest> Create(
        Guid outputContractId,
        string requestCode,
        string? notes = null,
        Guid? id = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestCode);

        var request = new OrchardSupplyRequest(
            id ?? Guid.NewGuid(),
            outputContractId,
            requestCode.Trim(),
            SupplyRequestStatus.Draft,
            null,
            string.IsNullOrWhiteSpace(notes) ? null : notes.Trim());

        return Result.Success(request);
    }

    public Result<SupplyRequestItem> AddItem(
        Guid contractItemId,
        decimal quantityNeeded,
        string qualityCriteria,
        DateOnly responseDeadline,
        DateOnly deliveryDeadline)
    {
        if (Status != SupplyRequestStatus.Draft)
        {
            return Result.Failure<SupplyRequestItem>(OrchardSupplyRequestErrors.InvalidStatusTransition);
        }

        var itemResult = SupplyRequestItem.Create(
            Id,
            contractItemId,
            quantityNeeded,
            qualityCriteria,
            responseDeadline,
            deliveryDeadline);

        if (itemResult.IsFailure)
        {
            return itemResult;
        }

        _requestItems.Add(itemResult.Value);
        return itemResult;
    }

    public Result Publish(DateOnly publishedDate)
    {
        if (Status != SupplyRequestStatus.Draft)
        {
            return Result.Failure(OrchardSupplyRequestErrors.InvalidStatusTransition);
        }

        Status = SupplyRequestStatus.Published;
        PublishedDate = publishedDate;
        return Result.Success();
    }
}

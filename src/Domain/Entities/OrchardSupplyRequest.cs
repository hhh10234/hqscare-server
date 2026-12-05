using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed record SupplyRequestDraftItem(Guid? Id, Guid ContractItemId, decimal QuantityNeeded,
    string QualityCriteria, DateOnly ResponseDeadline, DateOnly DeliveryDeadline);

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

    public byte[] RowVersion { get; private set; } = [];

    public Guid OutputContractId { get; private set; }

    public string RequestCode { get; private set; } = string.Empty;

    public SupplyRequestStatus Status { get; private set; }

    public DateOnly? PublishedDate { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public string? ClosureReason { get; private set; }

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

    public Result UpdateDraft(string? notes, IReadOnlyList<SupplyRequestDraftItem> items)
    {
        if (Status != SupplyRequestStatus.Draft)
        {
            return Result.Failure(OrchardSupplyRequestErrors.InvalidStatusTransition);
        }
        var suppliedIds = items.Where(i => i.Id.HasValue).Select(i => i.Id!.Value).ToArray();
        if (suppliedIds.Distinct().Count() != suppliedIds.Length || suppliedIds.Any(id => !_requestItems.Any(i => i.Id == id)))
        {
            return Result.Failure(OrchardSupplyRequestErrors.NotFound(Id));
        }
        var validated = new List<(Guid? ExistingId, SupplyRequestItem Item)>();
        foreach (var input in items)
        {
            if (input.QuantityNeeded <= 0 || input.QuantityNeeded > 99_999_999_999_999.9999m ||
                decimal.Round(input.QuantityNeeded, 4) != input.QuantityNeeded || input.QualityCriteria.Length > 1000)
            {
                return Result.Failure(SupplyRequestItemErrors.QualityCriteriaRequired);
            }
            var created = SupplyRequestItem.Create(Id, input.ContractItemId, input.QuantityNeeded, input.QualityCriteria,
                input.ResponseDeadline, input.DeliveryDeadline);
            if (created.IsFailure)
            {
                return Result.Failure(created.Error);
            }
            validated.Add((input.Id, created.Value));
        }
        foreach (var (existingId, item) in validated)
        {
            if (existingId.HasValue)
            {
                _requestItems.Single(i => i.Id == existingId.Value).ApplyDraftUpdate(item.ContractItemId, item.QuantityNeeded,
                    item.QualityCriteria, item.ResponseDeadline, item.DeliveryDeadline);
            }
            else
            {
                _requestItems.Add(item);
            }
        }
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        return Result.Success();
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

    // GBR-121/123: a closed request accepts no further commitments; existing commitments and allocations stay as history.
    public Result Close(string reason, DateTimeOffset closedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (Status == SupplyRequestStatus.Closed)
        {
            return Result.Failure(OrchardSupplyRequestErrors.InvalidStatusTransition);
        }

        Status = SupplyRequestStatus.Closed;
        ClosureReason = reason.Trim();
        ClosedAt = closedAt;
        return Result.Success();
    }
}

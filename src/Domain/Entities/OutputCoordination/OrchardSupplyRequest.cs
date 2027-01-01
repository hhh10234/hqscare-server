using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;

namespace HQSCare.Domain.Entities;

public sealed record SupplyRequestDraftItem(Guid? Id, Guid ContractItemId, decimal QuantityNeeded,
    string QualityCriteria, DateOnly ResponseDeadline, DateOnly DeliveryDeadline, decimal? MemberPurchasePrice = null,
    decimal? DowngradedMemberPrice = null, decimal ServiceFeePerUnit = 0m);

// A post-publish change to one item (GBR-123); null fields stay as they are.
public sealed record SupplyRequestItemChange(Guid ItemId, DateOnly? ResponseDeadline, decimal? QuantityNeeded,
    string? QualityCriteria, decimal? MemberPurchasePrice, decimal? DowngradedMemberPrice = null, decimal? ServiceFeePerUnit = null,
    DateOnly? DeliveryDeadline = null);

public sealed record SupplyRequestItemTerms(DateOnly ResponseDeadline, DateOnly DeliveryDeadline, decimal QuantityNeeded,
    string QualityCriteria, decimal? MemberPurchasePrice, decimal? DowngradedMemberPrice = null, decimal ServiceFeePerUnit = 0m)
{
    // GBR-131: new quality criteria or a lower member purchase price must be accepted again; raising a price, setting it for
    // the first time, changing the quantity or moving a deadline does not. The substandard price never does (AMENDMENT-v0.7 F3).
    // A higher service fee pays the orchard less, so it counts like a lower price (AMENDMENT-v0.9 D1).
    public static bool RequiresReconfirmation(SupplyRequestItemTerms before, SupplyRequestItemTerms after) =>
        !string.Equals(before.QualityCriteria, after.QualityCriteria, StringComparison.Ordinal) ||
        before.MemberPurchasePrice is { } oldPrice && after.MemberPurchasePrice is { } newPrice && newPrice < oldPrice ||
        after.ServiceFeePerUnit > before.ServiceFeePerUnit;
}

public sealed record SupplyRequestItemRevision(Guid ItemId, Guid ContractItemId, SupplyRequestItemTerms Before,
    SupplyRequestItemTerms After, int TermsVersionBefore = 1, int TermsVersionAfter = 1)
{
    public bool ReconfirmationRequired => TermsVersionAfter > TermsVersionBefore;
}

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

    // AMENDMENT-v0.8 B1 (GBR-140): after registration closes no new commitment or quantity change is accepted.
    public DateTimeOffset? RegistrationClosedAt { get; private set; }

    public Guid? RegistrationClosedBy { get; private set; }

    public bool RegistrationClosed => RegistrationClosedAt.HasValue;

    public Result CloseRegistration(Guid closedBy, DateTimeOffset closedAt)
    {
        var published = EnsurePublished();
        if (published.IsFailure)
        {
            return published;
        }
        if (RegistrationClosedAt.HasValue)
        {
            return Result.Failure(OfferResponseErrors.RegistrationAlreadyClosed);
        }
        RegistrationClosedAt = closedAt;
        RegistrationClosedBy = closedBy;
        return Result.Success();
    }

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
        DateOnly deliveryDeadline,
        decimal? memberPurchasePrice = null,
        decimal? downgradedMemberPrice = null,
        decimal serviceFeePerUnit = 0m)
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
            deliveryDeadline,
            memberPurchasePrice: memberPurchasePrice,
            downgradedMemberPrice: downgradedMemberPrice,
            serviceFeePerUnit: serviceFeePerUnit);

        if (itemResult.IsFailure)
        {
            return itemResult;
        }

        _requestItems.Add(itemResult.Value);
        return itemResult;
    }

    // B4 (AMENDMENT-v0.9 §8): removed items are listed explicitly, so a client that omits a row never deletes it by accident.
    public Result UpdateDraft(string? notes, IReadOnlyList<SupplyRequestDraftItem> items, IReadOnlyList<Guid>? removedItemIds = null)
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
        var removed = (removedItemIds ?? []).ToHashSet();
        if (removed.Any(id => suppliedIds.Contains(id) || !_requestItems.Any(i => i.Id == id)))
        {
            return Result.Failure(OrchardSupplyRequestErrors.NotFound(Id));
        }
        var validated = new List<(Guid? ExistingId, SupplyRequestItem Item)>();
        foreach (var input in items)
        {
            if (input.QuantityNeeded <= 0 || input.QuantityNeeded > 99_999_999_999_999.9999m ||
                !SupplyQuantity.HasValidScale(input.QuantityNeeded) || input.QualityCriteria.Length > 1000)
            {
                return Result.Failure(SupplyRequestItemErrors.QualityCriteriaRequired);
            }
            var created = SupplyRequestItem.Create(Id, input.ContractItemId, input.QuantityNeeded, input.QualityCriteria,
                input.ResponseDeadline, input.DeliveryDeadline, memberPurchasePrice: input.MemberPurchasePrice,
                downgradedMemberPrice: input.DowngradedMemberPrice, serviceFeePerUnit: input.ServiceFeePerUnit);
            if (created.IsFailure)
            {
                return Result.Failure(created.Error);
            }
            validated.Add((input.Id, created.Value));
        }
        _requestItems.RemoveAll(i => removed.Contains(i.Id));
        foreach (var (existingId, item) in validated)
        {
            if (existingId.HasValue)
            {
                _requestItems.Single(i => i.Id == existingId.Value).ApplyDraftUpdate(item.ContractItemId, item.QuantityNeeded,
                    item.QualityCriteria, item.ResponseDeadline, item.DeliveryDeadline, item.MemberPurchasePrice, item.DowngradedMemberPrice,
                    item.ServiceFeePerUnit);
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

    // GBR-123: after publishing, a response deadline may only move later (not before today, not past delivery); the delivery
    // deadline moves either way, from today on and not before the response deadline (AMENDMENT-v0.15). Quantity, criteria and
    // member price may change even with commitments (AMENDMENT-v0.6 D2); GBR-131 decides whether the terms version rises.
    // All changes are validated before any is applied.
    public Result<IReadOnlyList<SupplyRequestItemRevision>> ApplyChanges(IReadOnlyList<SupplyRequestItemChange> changes,
        DateOnly today)
    {
        var status = EnsurePublished();
        if (status.IsFailure)
        {
            return Result.Failure<IReadOnlyList<SupplyRequestItemRevision>>(status.Error);
        }
        var revisions = new List<(SupplyRequestItem Item, SupplyRequestItemRevision Revision)>();
        foreach (var change in changes)
        {
            var item = _requestItems.SingleOrDefault(i => i.Id == change.ItemId);
            if (item is null)
            {
                return Result.Failure<IReadOnlyList<SupplyRequestItemRevision>>(SupplyRequestItemErrors.NotFound(change.ItemId));
            }
            var before = item.Terms;
            var after = new SupplyRequestItemTerms(change.ResponseDeadline ?? before.ResponseDeadline,
                change.DeliveryDeadline ?? before.DeliveryDeadline, change.QuantityNeeded ?? before.QuantityNeeded, change.QualityCriteria?.Trim() ?? before.QualityCriteria,
                change.MemberPurchasePrice ?? before.MemberPurchasePrice, change.DowngradedMemberPrice ?? before.DowngradedMemberPrice,
                change.ServiceFeePerUnit ?? before.ServiceFeePerUnit);
            var checkedChange = Check(before, after, today);
            if (checkedChange.IsFailure)
            {
                return Result.Failure<IReadOnlyList<SupplyRequestItemRevision>>(checkedChange.Error);
            }
            var nextVersion = SupplyRequestItemTerms.RequiresReconfirmation(before, after) ? item.TermsVersion + 1 : item.TermsVersion;
            revisions.Add((item, new SupplyRequestItemRevision(item.Id, item.ContractItemId, before, after, item.TermsVersion, nextVersion)));
        }
        foreach (var (item, revision) in revisions)
        {
            item.ApplyPublishedChange(revision.After, revision.TermsVersionAfter);
        }
        return Result.Success<IReadOnlyList<SupplyRequestItemRevision>>(revisions.Select(r => r.Revision).ToArray());
    }

    // UC-024 6.3: the cooperative closes a published request early; commitments and allocations stay as history.
    public Result ClosePublished(string reason, DateTimeOffset closedAt)
    {
        var status = EnsurePublished();
        return status.IsFailure ? status : Close(reason, closedAt);
    }

    private Result EnsurePublished() => Status switch
    {
        SupplyRequestStatus.Published => Result.Success(),
        SupplyRequestStatus.Closed => Result.Failure(OrchardSupplyRequestErrors.AlreadyClosed),
        _ => Result.Failure(OrchardSupplyRequestErrors.InvalidStatusTransition)
    };

    private static Result Check(SupplyRequestItemTerms before, SupplyRequestItemTerms after, DateOnly today)
    {
        if (after == before)
        {
            return Result.Failure(OrchardSupplyRequestErrors.NoChanges);
        }
        if (after.ResponseDeadline != before.ResponseDeadline)
        {
            if (after.ResponseDeadline < before.ResponseDeadline)
            {
                return Result.Failure(SupplyRequestItemErrors.ResponseDeadlineNotExtended);
            }
            if (after.ResponseDeadline < today)
            {
                return Result.Failure(SupplyRequestItemErrors.ResponseDeadlineInPast);
            }
        }
        if (after.DeliveryDeadline != before.DeliveryDeadline && after.DeliveryDeadline < today)
        {
            return Result.Failure(SupplyRequestItemErrors.DeliveryDeadlineInPast);
        }
        if (after.ResponseDeadline > after.DeliveryDeadline)
        {
            return Result.Failure(SupplyRequestItemErrors.ResponseDeadlineExceedsDelivery);
        }
        if (after.QuantityNeeded <= 0 || after.QuantityNeeded > 99_999_999_999_999.9999m ||
            !SupplyQuantity.HasValidScale(after.QuantityNeeded))
        {
            throw new ArgumentOutOfRangeException(nameof(after), "Quantity needed must be positive with at most three decimals.");
        }
        if (string.IsNullOrWhiteSpace(after.QualityCriteria))
        {
            return Result.Failure(SupplyRequestItemErrors.QualityCriteriaRequired);
        }
        if (after.MemberPurchasePrice is { } price && !SupplyRequestItem.IsValidMemberPurchasePrice(price))
        {
            return Result.Failure(SupplyRequestItemErrors.MemberPurchasePriceInvalid);
        }
        if (!SupplyRequestItem.IsValidDowngradedPrice(after.DowngradedMemberPrice, after.MemberPurchasePrice))
        {
            return Result.Failure(SupplyRequestItemErrors.DowngradedPriceInvalid);
        }
        return SupplyRequestItem.IsValidServiceFee(after.ServiceFeePerUnit, after.MemberPurchasePrice)
            ? Result.Success()
            : Result.Failure(SupplyRequestItemErrors.ServiceFeeInvalid);
    }
}

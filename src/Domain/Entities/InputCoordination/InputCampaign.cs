using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class InputCampaign : BaseAuditableEntity
{
    private readonly List<CampaignItem> _campaignItems = [];
    private readonly List<InputDemand> _inputDemands = [];
    private readonly List<SupplierDelivery> _supplierDeliveries = [];
    private readonly List<InputHandover> _inputHandovers = [];

    private InputCampaign()
    {
    }

    private InputCampaign(
        Guid id,
        string campaignName,
        InputCampaignMode mode,
        string supplierArrangement,
        InputCampaignStatus status,
        DateOnly registrationDeadline,
        string? deliveryWindowNote,
        string? notes)
        : base(id)
    {
        CampaignName = campaignName;
        Mode = mode;
        SupplierArrangement = supplierArrangement;
        Status = status;
        RegistrationDeadline = registrationDeadline;
        DeliveryWindowNote = deliveryWindowNote;
        Notes = notes;
    }

    public string CampaignName { get; private set; } = string.Empty;
    public string CampaignCode { get; private set; } = string.Empty;
    public DateOnly? RegistrationStartDate { get; private set; }
    public DateOnly? ExpectedDeliveryDate { get; private set; }

    public InputCampaignMode Mode { get; private set; }

    public string SupplierArrangement { get; private set; } = string.Empty;

    public InputCampaignStatus Status { get; private set; }

    public DateOnly RegistrationDeadline { get; private set; }

    public string? DeliveryWindowNote { get; private set; }

    public string? Notes { get; private set; }

    public IReadOnlyCollection<CampaignItem> CampaignItems => _campaignItems.AsReadOnly();

    public IReadOnlyCollection<InputDemand> InputDemands => _inputDemands.AsReadOnly();

    public IReadOnlyCollection<SupplierDelivery> SupplierDeliveries => _supplierDeliveries.AsReadOnly();

    public IReadOnlyCollection<InputHandover> InputHandovers => _inputHandovers.AsReadOnly();

    public bool IsUnusedDraft => Status == InputCampaignStatus.Draft
        && _inputDemands.Count == 0 && _supplierDeliveries.Count == 0 && _inputHandovers.Count == 0;

    public Result ApplyDraft(InputCampaign proposed)
    {
        if (!IsUnusedDraft)
        {
            return Result.Failure(InputCampaignErrors.CampaignAlreadyClosed);
        }

        var replacement = proposed.CampaignItems.ToDictionary(item => item.InputProductId);
        _campaignItems.RemoveAll(item => !replacement.ContainsKey(item.InputProductId));
        var remaining = _campaignItems.ToDictionary(item => item.InputProductId);
        foreach (var item in proposed.CampaignItems)
        {
            if (remaining.TryGetValue(item.InputProductId, out var existing))
            {
                existing.ApplyDraftItem(item);
            }
            else
            {
                _campaignItems.Add(item);
            }
        }

        CampaignName = proposed.CampaignName;
        Mode = proposed.Mode;
        SupplierArrangement = proposed.SupplierArrangement;
        RegistrationStartDate = proposed.RegistrationStartDate;
        RegistrationDeadline = proposed.RegistrationDeadline;
        ExpectedDeliveryDate = proposed.ExpectedDeliveryDate;
        DeliveryWindowNote = proposed.DeliveryWindowNote;
        Notes = proposed.Notes;
        return Result.Success();
    }

    public Result CloseRegistrationEarly()
    {
        if (Status != InputCampaignStatus.Open)
        {
            return Result.Failure(InputCampaignErrors.CampaignNotOpen);
        }

        Status = InputCampaignStatus.RegistrationClosed;
        return Result.Success();
    }

    public Result CancelBeforePurchase()
    {
        if (Status is not (InputCampaignStatus.Open or InputCampaignStatus.RegistrationClosed)
            || _supplierDeliveries.Count != 0 || _inputHandovers.Count != 0
            || _campaignItems.Any(item => item.PurchasedQuantity.HasValue || item.UnitPrice.HasValue))
        {
            return Result.Failure(InputCampaignErrors.CancellationNotAllowed);
        }

        Status = InputCampaignStatus.Cancelled;
        return Result.Success();
    }

    public static Result<InputCampaign> Create(
        string campaignName,
        InputCampaignMode mode,
        string supplierArrangement,
        DateOnly registrationDeadline,
        string? deliveryWindowNote = null,
        string? notes = null,
        Guid? id = null,
        DateOnly? registrationStartDate = null,
        DateOnly? expectedDeliveryDate = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(campaignName);
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierArrangement);

        if (registrationStartDate > registrationDeadline)
        {
            return Result.Failure<InputCampaign>(InputCampaignErrors.InvalidRegistrationPeriod);
        }

        var campaign = new InputCampaign(
            id ?? Guid.NewGuid(),
            campaignName.Trim(),
            mode,
            supplierArrangement.Trim(),
            InputCampaignStatus.Draft,
            registrationDeadline,
            string.IsNullOrWhiteSpace(deliveryWindowNote) ? null : deliveryWindowNote.Trim(),
            string.IsNullOrWhiteSpace(notes) ? null : notes.Trim());

        campaign.CampaignCode = "IC-" + campaign.Id.ToString("N").ToUpperInvariant();
        campaign.RegistrationStartDate = registrationStartDate;
        campaign.ExpectedDeliveryDate = expectedDeliveryDate;

        return Result.Success(campaign);
    }

    public Result<CampaignItem> AddItem(
        Guid inputProductId,
        Guid unitId,
        decimal estimatedUnitPrice,
        decimal? offeredQuantity = null,
        string? supplierReference = null,
        DateOnly? expectedDeliveryDate = null)
    {
        if (Status != InputCampaignStatus.Draft)
        {
            return Result.Failure<CampaignItem>(InputCampaignErrors.CampaignAlreadyClosed);
        }

        if (Mode == InputCampaignMode.QuantityLimitedOffer && (!offeredQuantity.HasValue || offeredQuantity.Value <= 0))
        {
            return Result.Failure<CampaignItem>(InputCampaignErrors.InvalidOfferedQuantity);
        }

        if (estimatedUnitPrice < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(estimatedUnitPrice), "Estimated unit price cannot be negative.");
        }

        var itemResult = CampaignItem.Create(
            Id,
            inputProductId,
            unitId,
            estimatedUnitPrice,
            offeredQuantity,
            supplierReference,
            expectedDeliveryDate);

        if (itemResult.IsFailure)
        {
            return itemResult;
        }

        _campaignItems.Add(itemResult.Value);
        return itemResult;
    }

    public Result Publish(DateOnly currentDate,
        IReadOnlyDictionary<Guid, (Guid StockUnitId, decimal Factor)>? snapshots = null)
    {
        if (Status != InputCampaignStatus.Draft)
        {
            return Result.Failure(InputCampaignErrors.CampaignAlreadyClosed);
        }

        if (_campaignItems.Count == 0 || RegistrationDeadline <= currentDate)
        {
            return Result.Failure(InputCampaignErrors.CannotPublishWithoutItemsOrValidDeadline);
        }

        if (snapshots is not null)
        {
            foreach (var item in _campaignItems)
            {
                if (snapshots.TryGetValue(item.Id, out var units) && !item.IsValidConversion(units.StockUnitId, units.Factor))
                {
                    return Result.Failure(InputCoordinationErrors.InvalidRequest);
                }
            }

            foreach (var item in _campaignItems)
            {
                if (snapshots.TryGetValue(item.Id, out var units))
                {
                    item.FreezeUnits(units.StockUnitId, units.Factor);
                }
            }
        }

        Status = InputCampaignStatus.Open;
        return Result.Success();
    }

    public Result CloseRegistration(DateOnly currentDate)
    {
        if (Status != InputCampaignStatus.Open)
        {
            return Result.Failure(InputCampaignErrors.CampaignNotOpen);
        }

        if (currentDate <= RegistrationDeadline)
        {
            return Result.Failure(InputCampaignErrors.CampaignNotOpen);
        }

        Status = InputCampaignStatus.RegistrationClosed;
        return Result.Success();
    }

    public Result ConfirmPurchase(IReadOnlyCollection<InputDemand> allDemands)
    {
        if (Status != InputCampaignStatus.RegistrationClosed)
        {
            return Result.Failure(InputCampaignErrors.CampaignNotReadyForPurchase);
        }

        if (allDemands is null || allDemands.Any(d => d.InputCampaignId != Id))
        {
            return Result.Failure(InputCampaignErrors.ContextResolutionFailed);
        }

        foreach (var item in _campaignItems)
        {
            if (!item.PurchasedQuantity.HasValue || item.PurchasedQuantity.Value < 0 ||
                !item.UnitPrice.HasValue || item.UnitPrice.Value < 0)
            {
                return Result.Failure(CampaignItemErrors.PurchasedQuantityAndPriceRequired);
            }
        }

        var originalAllocations = new Dictionary<InputDemand, decimal?>();
        foreach (var d in allDemands)
        {
            originalAllocations[d] = d.AllocatedQuantity;
        }

        foreach (var item in _campaignItems)
        {
            var itemDemands = allDemands.Where(d => d.CampaignItemId == item.Id).ToList();
            decimal totalRequested = itemDemands.Sum(d => d.RequestedQuantity);
            if (item.PurchasedQuantity.HasValue && item.PurchasedQuantity.Value == totalRequested)
            {
                foreach (var demand in itemDemands)
                {
                    demand.ResetAllocation();
                }

                foreach (var demand in itemDemands)
                {
                    var otherDemandsForItem = itemDemands.Where(d => d.Id != demand.Id).ToList();
                    var allocResult = demand.Allocate(demand.RequestedQuantity, item, otherDemandsForItem);
                    if (allocResult.IsFailure)
                    {
                        foreach (var (d, origVal) in originalAllocations)
                        {
                            d.RestoreAllocation(origVal);
                        }
                        return allocResult;
                    }
                }
            }
        }

        Status = InputCampaignStatus.Purchased;
        return Result.Success();
    }
}

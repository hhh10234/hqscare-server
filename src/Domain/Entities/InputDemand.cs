using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed partial class InputDemand : BaseAuditableEntity
{
    private InputDemand()
    {
    }

    private InputDemand(
        Guid id,
        Guid inputCampaignId,
        Guid campaignItemId,
        Guid memberOrchardId,
        decimal requestedQuantity,
        decimal? allocatedQuantity,
        DateOnly registrationDate,
        string? notes)
        : base(id)
    {
        InputCampaignId = inputCampaignId;
        CampaignItemId = campaignItemId;
        MemberOrchardId = memberOrchardId;
        RequestedQuantity = requestedQuantity;
        AllocatedQuantity = allocatedQuantity;
        RegistrationDate = registrationDate;
        Notes = notes;
    }

    public Guid InputCampaignId { get; private set; }

    public Guid CampaignItemId { get; private set; }

    public Guid MemberOrchardId { get; private set; }

    public decimal RequestedQuantity { get; private set; }

    public decimal? AllocatedQuantity { get; private set; }

    public DateOnly RegistrationDate { get; private set; }

    public string? Notes { get; private set; }

    public InputCampaign? InputCampaign { get; private set; }

    public CampaignItem? CampaignItem { get; private set; }

    public MemberOrchard? MemberOrchard { get; private set; }

    public static Result<InputDemand> Create(
        Guid inputCampaignId,
        Guid campaignItemId,
        Guid memberOrchardId,
        decimal requestedQuantity,
        DateOnly registrationDate,
        InputCampaign? inputCampaign = null,
        string? notes = null,
        Guid? id = null)
    {
        if (requestedQuantity <= 0)
        {
            return Result.Failure<InputDemand>(InputDemandErrors.QuantityMustBePositive);
        }

        if (inputCampaign is null || inputCampaign.Id != inputCampaignId)
        {
            return Result.Failure<InputDemand>(InputCampaignErrors.CampaignNotOpen);
        }

        if (inputCampaign.Status != Enums.InputCampaignStatus.Open)
        {
            return Result.Failure<InputDemand>(InputCampaignErrors.CampaignNotOpen);
        }

        if (inputCampaign.RegistrationStartDate is { } start && registrationDate < start)
        {
            return Result.Failure<InputDemand>(InputCampaignErrors.RegistrationNotStarted);
        }

        if (registrationDate > inputCampaign.RegistrationDeadline)
        {
            return Result.Failure<InputDemand>(InputCampaignErrors.RegistrationDeadlineExpired);
        }

        var demand = new InputDemand(
            id ?? Guid.NewGuid(),
            inputCampaignId,
            campaignItemId,
            memberOrchardId,
            requestedQuantity,
            null,
            registrationDate,
            string.IsNullOrWhiteSpace(notes) ? null : notes.Trim());

        return Result.Success(demand);
    }

    public Result Allocate(
        decimal allocatedQuantity,
        CampaignItem campaignItem,
        IReadOnlyCollection<InputDemand> otherDemands)
    {
        if (allocatedQuantity < 0)
        {
            return Result.Failure(InputDemandErrors.NegativeAllocatedQuantity);
        }

        if (campaignItem is null || campaignItem.Id != CampaignItemId)
        {
            return Result.Failure(CampaignItemErrors.NotFound(campaignItem?.Id ?? Guid.Empty));
        }

        if (otherDemands is null || otherDemands.Any(d => d.CampaignItemId != CampaignItemId))
        {
            return Result.Failure(CampaignItemErrors.ContextResolutionFailed);
        }

        if (!campaignItem.PurchasedQuantity.HasValue || campaignItem.PurchasedQuantity.Value < 0)
        {
            return Result.Failure(CampaignItemErrors.AllocationExceedsPurchasedQuantity);
        }

        var knownDemands = new Dictionary<Guid, InputDemand>();

        foreach (var d in campaignItem.InputDemands)
        {
            if (d.Id != Id)
            {
                knownDemands[d.Id] = d;
            }
        }

        foreach (var d in otherDemands)
        {
            if (d.Id != Id)
            {
                knownDemands[d.Id] = d;
            }
        }

        decimal priorAllocated = knownDemands.Values.Sum(d => d.AllocatedQuantity ?? 0m);

        if (priorAllocated + allocatedQuantity > campaignItem.PurchasedQuantity.Value)
        {
            return Result.Failure(CampaignItemErrors.AllocationExceedsPurchasedQuantity);
        }

        AllocatedQuantity = allocatedQuantity;
        campaignItem.AttachDemand(this);
        return Result.Success();
    }

    internal void ResetAllocation() => AllocatedQuantity = null;

    internal void RestoreAllocation(decimal? priorQuantity) => AllocatedQuantity = priorQuantity;

    public Result UpdateQuantity(decimal newQuantity, InputCampaign inputCampaign, DateOnly currentDate)
    {
        if (inputCampaign is null || inputCampaign.Id != InputCampaignId)
        {
            return Result.Failure(InputCampaignErrors.CampaignNotOpen);
        }

        if (inputCampaign.Status != Enums.InputCampaignStatus.Open)
        {
            return Result.Failure(InputCampaignErrors.CampaignNotOpen);
        }

        if (inputCampaign.RegistrationStartDate is { } start && currentDate < start)
        {
            return Result.Failure(InputCampaignErrors.RegistrationNotStarted);
        }

        if (currentDate > inputCampaign.RegistrationDeadline)
        {
            return Result.Failure(InputCampaignErrors.RegistrationDeadlineExpired);
        }

        if (newQuantity <= 0)
        {
            return Result.Failure(InputDemandErrors.QuantityMustBePositive);
        }

        RequestedQuantity = newQuantity;
        RegistrationDate = currentDate;
        return Result.Success();
    }

    public Result Withdraw(InputCampaign inputCampaign, DateOnly currentDate)
    {
        if (inputCampaign is null || inputCampaign.Id != InputCampaignId)
        {
            return Result.Failure(InputCampaignErrors.CampaignNotOpen);
        }

        if (inputCampaign.Status != Enums.InputCampaignStatus.Open)
        {
            return Result.Failure(InputCampaignErrors.CampaignNotOpen);
        }

        if (inputCampaign.RegistrationStartDate is { } start && currentDate < start)
        {
            return Result.Failure(InputCampaignErrors.RegistrationNotStarted);
        }

        if (currentDate > inputCampaign.RegistrationDeadline)
        {
            return Result.Failure(InputCampaignErrors.RegistrationDeadlineExpired);
        }

        RequestedQuantity = 0;
        return Result.Success();
    }
}

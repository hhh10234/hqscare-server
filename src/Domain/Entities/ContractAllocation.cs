using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class ContractAllocation : BaseAuditableEntity
{
    private ContractAllocation()
    {
    }

    private ContractAllocation(
        Guid id,
        Guid memberOrchardId,
        Guid supplyRequestItemId,
        decimal allocatedQuantity,
        DateOnly allocationDate,
        string? notes)
        : base(id)
    {
        MemberOrchardId = memberOrchardId;
        SupplyRequestItemId = supplyRequestItemId;
        AllocatedQuantity = allocatedQuantity;
        AcceptedQuantity = allocatedQuantity;
        ResponseStatus = OfferResponseStatus.Accepted;
        AllocationDate = allocationDate;
        Notes = notes;
    }

    /// <summary>Days the orchard has to answer a new or increased allocation (AMENDMENT-v0.8 B2).</summary>
    public const int ResponseDays = 2;

    public byte[] RowVersion { get; private set; } = [];

    public Guid MemberOrchardId { get; private set; }

    public Guid SupplyRequestItemId { get; private set; }

    /// <summary>Quantity the cooperative offers (F4).</summary>
    public decimal AllocatedQuantity { get; private set; }

    /// <summary>Part of the offer the orchard has accepted; deliveries count against it (F4).</summary>
    public decimal AcceptedQuantity { get; private set; }

    public OfferResponseStatus ResponseStatus { get; private set; }

    public DateOnly? ResponseDeadline { get; private set; }

    public DateTimeOffset? RespondedAt { get; private set; }

    public string? DeclineReason { get; private set; }

    /// <summary>Pending-answer reminders already sent (JOB-06, at most 3).</summary>
    public int ReminderCount { get; private set; }

    public DateOnly AllocationDate { get; private set; }

    public string? Notes { get; private set; }

    public MemberOrchard? MemberOrchard { get; private set; }

    public SupplyRequestItem? SupplyRequestItem { get; private set; }

    public Result Revise(decimal quantity, DateOnly allocationDate)
    {
        if (quantity < 0)
        {
            return Result.Failure(ContractAllocationErrors.NegativeAllocatedQuantity);
        }
        AllocatedQuantity = quantity;
        AllocationDate = allocationDate;
        return Result.Success();
    }

    // AMENDMENT-v0.8 B2: an increase above the accepted part asks the orchard again (pending, answer within 2 days);
    // a decrease applies at once to both quantities. The orchard keeps delivering its accepted part while it decides.
    public Result Offer(decimal quantity, DateOnly today)
    {
        if (quantity < 0)
        {
            return Result.Failure(ContractAllocationErrors.NegativeAllocatedQuantity);
        }
        var increased = quantity > AllocatedQuantity;
        AllocatedQuantity = quantity;
        AllocationDate = today;
        if (quantity <= AcceptedQuantity)
        {
            AcceptedQuantity = quantity;
            if (ResponseStatus == OfferResponseStatus.Pending)
            {
                ResponseStatus = OfferResponseStatus.Accepted;
                ResponseDeadline = null;
            }
            return Result.Success();
        }
        if (increased || ResponseStatus != OfferResponseStatus.Pending)
        {
            ResponseStatus = OfferResponseStatus.Pending;
            ResponseDeadline = today.AddDays(ResponseDays);
            RespondedAt = null;
            DeclineReason = null;
            ReminderCount = 0;
        }
        return Result.Success();
    }

    public Result Accept(DateOnly today, DateTimeOffset now)
    {
        var open = EnsureAnswerable(today);
        if (open.IsFailure)
        {
            return open;
        }
        AcceptedQuantity = AllocatedQuantity;
        ResponseStatus = OfferResponseStatus.Accepted;
        RespondedAt = now;
        return Result.Success();
    }

    // A declined new allocation goes back to zero; a declined increase goes back to the accepted part.
    public Result Decline(string? reason, DateOnly today, DateTimeOffset now)
    {
        var open = EnsureAnswerable(today);
        if (open.IsFailure)
        {
            return open;
        }
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
        {
            return Result.Failure(OfferResponseErrors.DeclineReasonRequired);
        }
        AllocatedQuantity = AcceptedQuantity;
        ResponseStatus = OfferResponseStatus.Declined;
        DeclineReason = reason.Trim();
        RespondedAt = now;
        return Result.Success();
    }

    // B4: an approved adjustment lowers both the offer and the accepted part.
    public void ReduceTo(decimal quantity)
    {
        AllocatedQuantity = Math.Min(AllocatedQuantity, quantity);
        AcceptedQuantity = Math.Min(AcceptedQuantity, quantity);
        if (ResponseStatus == OfferResponseStatus.Pending && AllocatedQuantity <= AcceptedQuantity)
        {
            ResponseStatus = OfferResponseStatus.Accepted;
            ResponseDeadline = null;
        }
    }

    public void MarkReminded() => ReminderCount++;

    private Result EnsureAnswerable(DateOnly today)
    {
        if (ResponseStatus != OfferResponseStatus.Pending)
        {
            return Result.Failure(OfferResponseErrors.NotPending);
        }
        return ResponseDeadline is { } deadline && today > deadline
            ? Result.Failure(OfferResponseErrors.ResponsePeriodEnded)
            : Result.Success();
    }

    // B2: a new allocation made through the allocation plan waits for the orchard's answer.
    public static Result<ContractAllocation> Propose(Guid memberOrchardId, Guid supplyRequestItemId, decimal quantity, DateOnly today)
    {
        var created = Create(memberOrchardId, supplyRequestItemId, 0m, today);
        if (created.IsFailure)
        {
            return created;
        }
        var offered = created.Value.Offer(quantity, today);
        return offered.IsFailure ? Result.Failure<ContractAllocation>(offered.Error) : created;
    }

    // Seeds and legacy data: an allocation that is already accepted.
    public static Result<ContractAllocation> Create(
        Guid memberOrchardId,
        Guid supplyRequestItemId,
        decimal allocatedQuantity,
        DateOnly allocationDate,
        string? notes = null,
        Guid? id = null)
    {
        if (allocatedQuantity < 0)
        {
            return Result.Failure<ContractAllocation>(ContractAllocationErrors.NegativeAllocatedQuantity);
        }

        var allocation = new ContractAllocation(
            id ?? Guid.NewGuid(),
            memberOrchardId,
            supplyRequestItemId,
            allocatedQuantity,
            allocationDate,
            string.IsNullOrWhiteSpace(notes) ? null : notes.Trim());

        return Result.Success(allocation);
    }
}

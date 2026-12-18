using HQSCare.Domain.Common;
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
        AllocationDate = allocationDate;
        Notes = notes;
    }

    public byte[] RowVersion { get; private set; } = [];

    public Guid MemberOrchardId { get; private set; }

    public Guid SupplyRequestItemId { get; private set; }

    public decimal AllocatedQuantity { get; private set; }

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

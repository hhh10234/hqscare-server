using HQSCare.Application.Features.Commitments;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Application.Features.SupplyCapacity;
using HQSCare.Application.Features.SupplyCapacity.Common;
using HQSCare.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using HQSCare.Application.Features.Commitments.Validation;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CommitmentMutationContext(ApplicationDbContext db, ISupplyCapacityQueries capacity) : ICommitmentMutationContext, IOutputCommitmentRepository
{
    public Guid? LockedContractId { get; private set; }
    public void PinLockedContract(Guid contractId) => LockedContractId = contractId;

    public async Task<Result<Guid>> ResolveContractAsync(Guid orchardId, IReadOnlyList<Guid> itemIds, Guid actorId, CancellationToken ct)
    {
        if (!await db.MemberOrchards.AsNoTracking().AnyAsync(o => o.Id == orchardId && o.OwnerId == actorId && o.Status == OrchardStatus.Active, ct))
        {
            return Result.Failure<Guid>(MemberOrchardErrors.NotFound(orchardId));
        }
        var items = await db.SupplyRequestItems.AsNoTracking().Where(i => itemIds.Contains(i.Id) &&
            i.OrchardSupplyRequest!.Status != SupplyRequestStatus.Draft)
            .Select(i => new { i.Id, i.OrchardSupplyRequest!.OutputContractId }).ToListAsync(ct);
        if (items.Count != itemIds.Count)
        {
            return Result.Failure<Guid>(OutputCommitmentErrors.NotFound(Guid.Empty));
        }
        var contracts = items.Select(i => i.OutputContractId).Distinct().ToArray();
        if (contracts.Length != 1)
        {
            return Result.Failure<Guid>(new ValidationError(new Dictionary<string, string[]> { ["items"] = ["All commitment items must belong to one contract."] },
                [new ValidationErrorItem("items", CommitmentValidationCodes.ItemsInvalidValue, "All commitment items must belong to one contract.")]));
        }
        return Result.Success(contracts[0]);
    }

    public Task<Guid?> ResolveSupplyItemAsync(Guid orchardId, Guid commitmentId, Guid actorId, CancellationToken ct) =>
        db.OutputCommitments.AsNoTracking().Where(c => c.Id == commitmentId && c.MemberOrchardId == orchardId &&
            c.MemberOrchard!.OwnerId == actorId).Select(c => (Guid?)c.SupplyRequestItemId).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<SupplyRequestItem>> LoadItemsAsync(IReadOnlyList<Guid> ids, CancellationToken ct) =>
        await db.SupplyRequestItems.Include(i => i.OrchardSupplyRequest).Where(i => ids.Contains(i.Id)).ToListAsync(ct);

    public Task<bool> HasActiveLotsAsync(Guid orchardId, Guid supplyRequestItemId, CancellationToken ct) =>
        db.DeliveryLots.AsNoTracking().AnyAsync(l => l.MemberOrchardId == orchardId && l.SupplyRequestItemId == supplyRequestItemId &&
            l.Status != DeliveryLotStatus.Cancelled, ct);

    public Task<CommitmentAllocationInfo?> GetAllocationAsync(Guid orchardId, Guid supplyRequestItemId, CancellationToken ct) =>
        db.ContractAllocations.AsNoTracking().Where(a => a.MemberOrchardId == orchardId && a.SupplyRequestItemId == supplyRequestItemId)
            .Select(a => new CommitmentAllocationInfo(a.MemberOrchard!.OrchardName, a.AllocatedQuantity, a.AcceptedQuantity)).SingleOrDefaultAsync(ct);

    public Task<ContractAllocation?> GetTrackedAllocationAsync(Guid orchardId, Guid supplyRequestItemId, CancellationToken ct) =>
        db.ContractAllocations.SingleOrDefaultAsync(a => a.MemberOrchardId == orchardId && a.SupplyRequestItemId == supplyRequestItemId, ct);

    public Task<CommitmentAdjustmentRequest?> GetPendingAdjustmentAsync(Guid commitmentId, CancellationToken ct) =>
        db.CommitmentAdjustmentRequests.SingleOrDefaultAsync(r => r.OutputCommitmentId == commitmentId && r.Status == CommitmentAdjustmentStatus.Pending, ct);

    public async Task<bool> ExceedsExpectedYieldAsync(Guid orchardId, Guid supplyRequestItemId, decimal quantity, Guid? excludedCommitmentId,
        CancellationToken ct)
    {
        var item = await db.SupplyRequestItems.AsNoTracking().Where(i => i.Id == supplyRequestItemId)
            .Select(i => new { i.ContractItem!.FruitTypeId, i.ContractItem.VarietyId, UnitCode = i.ContractItem.Unit!.Code }).SingleAsync(ct);
        if (HarvestMassUnit.GetConversionFactor(item.UnitCode) is not { } factor)
        {
            return false;
        }
        var facts = await capacity.GetFactsAsync(item.FruitTypeId, item.VarietyId, orchardId, ct);
        return SupplyCapacityCalculator.RemainingKg(facts, excludedCommitmentId) is { } remaining && quantity * factor > remaining;
    }

    public async Task StageCommitmentChangedAsync(Guid commitmentId, Guid actorId, DateTimeOffset occurredAt, string message, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Commitment notification snapshot requires a contract transaction.");
        }
        var eventId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Fe02NotificationJobs (EventId,EventKind,TargetId,OriginalActorId,OccurredAt,Detail,Status,LeaseGeneration)
            VALUES ({eventId},{"CommitmentChanged"},{commitmentId},{actorId},{occurredAt},{message},{"Pending"},{0L});
            INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status)
            SELECT {eventId},Id,{"Pending"} FROM Users
            WHERE IsActive=1 AND IsDeleted=0 AND Role={"CooperativeRepresentative"};
            """, ct);
    }

    public Task AddRangeAsync(IReadOnlyList<OutputCommitment> commitments, CancellationToken ct) => db.OutputCommitments.AddRangeAsync(commitments, ct);
    public Task<OutputCommitment?> GetByIdAsync(Guid orchardId, Guid id, CancellationToken ct) =>
        db.OutputCommitments.Include(c => c.SupplyRequestItem).ThenInclude(i => i!.OrchardSupplyRequest)
            .SingleOrDefaultAsync(c => c.Id == id && c.MemberOrchardId == orchardId, ct);
}

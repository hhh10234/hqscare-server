using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OfferResponses;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

// AMENDMENT-v0.8 B2-B4: reads and writes behind the allocation and supplementary responses and commitment adjustments.
internal sealed class OfferResponseContext(ApplicationDbContext db) : IOfferResponseContext
{
    public Task<Guid?> ResolveContractAsync(OfferTarget target, Guid id, CancellationToken ct) => target switch
    {
        OfferTarget.Allocation => db.ContractAllocations.AsNoTracking().Where(a => a.Id == id)
            .Select(a => (Guid?)a.SupplyRequestItem!.ContractItem!.OutputContractId).SingleOrDefaultAsync(ct),
        OfferTarget.Supplementary => db.SupplementaryRequests.AsNoTracking().Where(s => s.Id == id)
            .Select(s => (Guid?)s.ContractItem!.OutputContractId).SingleOrDefaultAsync(ct),
        OfferTarget.SettlementStatement => db.SettlementStatements.AsNoTracking().Where(s => s.Id == id)
            .Select(s => (Guid?)s.OutputContractId).SingleOrDefaultAsync(ct),
        _ => db.CommitmentAdjustmentRequests.AsNoTracking().Where(r => r.Id == id)
            .Select(r => (Guid?)r.OutputCommitment!.SupplyRequestItem!.ContractItem!.OutputContractId).SingleOrDefaultAsync(ct)
    };

    public async Task<OfferContext<ContractAllocation>?> GetOwnAllocationAsync(Guid orchardId, Guid id, Guid ownerId, CancellationToken ct)
    {
        var allocation = await db.ContractAllocations.Include(a => a.MemberOrchard)
            .SingleOrDefaultAsync(a => a.Id == id && a.MemberOrchardId == orchardId && a.MemberOrchard!.OwnerId == ownerId, ct);
        if (allocation is null)
        {
            return null;
        }
        var status = await db.SupplyRequestItems.AsNoTracking().Where(i => i.Id == allocation.SupplyRequestItemId)
            .Select(i => i.ContractItem!.OutputContract!.Status).SingleAsync(ct);
        return new OfferContext<ContractAllocation>(allocation, status, allocation.MemberOrchard!.OrchardName);
    }

    public async Task<OfferContext<SupplementaryRequest>?> GetOwnSupplementaryAsync(Guid orchardId, Guid id, Guid ownerId, CancellationToken ct)
    {
        var request = await db.SupplementaryRequests.Include(s => s.MemberOrchard)
            .SingleOrDefaultAsync(s => s.Id == id && s.MemberOrchardId == orchardId && s.MemberOrchard!.OwnerId == ownerId, ct);
        if (request is null)
        {
            return null;
        }
        var status = await db.ContractItems.AsNoTracking().Where(i => i.Id == request.ContractItemId)
            .Select(i => i.OutputContract!.Status).SingleAsync(ct);
        return new OfferContext<SupplementaryRequest>(request, status, request.MemberOrchard!.OrchardName);
    }

    public Task<ContractAllocation?> GetAllocationForCommitmentAsync(OutputCommitment commitment, CancellationToken ct) =>
        db.ContractAllocations.Include(a => a.MemberOrchard)
            .SingleOrDefaultAsync(a => a.MemberOrchardId == commitment.MemberOrchardId && a.SupplyRequestItemId == commitment.SupplyRequestItemId, ct);

    public async Task<decimal> GetCountedDeliveredAsync(Guid orchardId, Guid supplyRequestItemId, CancellationToken ct) =>
        await db.DeliveryLots.AsNoTracking().Where(l => l.MemberOrchardId == orchardId && l.SupplyRequestItemId == supplyRequestItemId &&
                l.SupplementaryRequestId == null && l.Status != DeliveryLotStatus.Cancelled)
            .SumAsync(l => (decimal?)(l.Status == DeliveryLotStatus.Inspected ? l.AcceptedQuantity ?? 0m
                : l.Status == DeliveryLotStatus.Received ? l.ReceivedQuantity ?? l.DeliveredQuantity : l.DeliveredQuantity), ct) ?? 0m;

    public Task<bool> HasPendingAdjustmentAsync(Guid commitmentId, CancellationToken ct) =>
        db.CommitmentAdjustmentRequests.AnyAsync(r => r.OutputCommitmentId == commitmentId && r.Status == CommitmentAdjustmentStatus.Pending, ct);

    public async Task AddAdjustmentAsync(CommitmentAdjustmentRequest request, CancellationToken ct) =>
        await db.CommitmentAdjustmentRequests.AddAsync(request, ct);

    public async Task<AdjustmentContext?> GetAdjustmentAsync(Guid id, CancellationToken ct)
    {
        var request = await db.CommitmentAdjustmentRequests.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (request is null)
        {
            return null;
        }
        var commitment = await db.OutputCommitments.SingleAsync(c => c.Id == request.OutputCommitmentId, ct);
        var allocation = await db.ContractAllocations.SingleOrDefaultAsync(a => a.MemberOrchardId == commitment.MemberOrchardId &&
            a.SupplyRequestItemId == commitment.SupplyRequestItemId, ct);
        var status = await db.SupplyRequestItems.AsNoTracking().Where(i => i.Id == commitment.SupplyRequestItemId)
            .Select(i => i.ContractItem!.OutputContract!.Status).SingleAsync(ct);
        var owner = await db.MemberOrchards.AsNoTracking().Where(o => o.Id == commitment.MemberOrchardId).Select(o => o.OwnerId).SingleAsync(ct);
        var delivered = await GetCountedDeliveredAsync(commitment.MemberOrchardId, commitment.SupplyRequestItemId, ct);
        return new AdjustmentContext(request, commitment, allocation, status, owner, delivered);
    }

    public async Task<IReadOnlyList<OrchardAllocationResponse>?> ListOrchardAllocationsAsync(Guid orchardId, Guid ownerId, OfferResponseStatus? status,
        CancellationToken ct)
    {
        if (!await db.MemberOrchards.AsNoTracking().AnyAsync(o => o.Id == orchardId && o.OwnerId == ownerId, ct))
        {
            return null;
        }
        return await db.ContractAllocations.AsNoTracking()
            .Where(a => a.MemberOrchardId == orchardId && (status == null || a.ResponseStatus == status) &&
                (a.AllocatedQuantity > 0m || a.ResponseStatus == OfferResponseStatus.Declined))
            .OrderByDescending(a => a.ResponseStatus == OfferResponseStatus.Pending).ThenBy(a => a.ResponseDeadline).ThenBy(a => a.Id)
            .Select(a => new OrchardAllocationResponse(a.Id, a.SupplyRequestItemId, a.SupplyRequestItem!.ContractItem!.OutputContractId,
                a.SupplyRequestItem.ContractItem.OutputContract!.ContractCode, a.SupplyRequestItem.OrchardSupplyRequest!.RequestCode,
                a.SupplyRequestItem.ContractItem.FruitType!.Name, a.SupplyRequestItem.ContractItem.Variety == null ? null : a.SupplyRequestItem.ContractItem.Variety.Name,
                a.SupplyRequestItem.ContractItem.Grade, a.SupplyRequestItem.ContractItem.Unit!.Code, a.AllocatedQuantity, a.AcceptedQuantity,
                a.ResponseStatus, a.ResponseDeadline, a.DeclineReason, a.SupplyRequestItem.DeliveryDeadline,
                db.OutputCommitments.Where(c => c.DeletedAt == null && c.MemberOrchardId == orchardId && c.SupplyRequestItemId == a.SupplyRequestItemId)
                    .Select(c => (Guid?)c.Id).FirstOrDefault(),
                db.OutputCommitments.Where(c => c.DeletedAt == null && c.MemberOrchardId == orchardId && c.SupplyRequestItemId == a.SupplyRequestItemId)
                    .Select(c => (decimal?)c.CommittedQuantity).FirstOrDefault(),
                db.CommitmentAdjustmentRequests.Where(r => r.Status == CommitmentAdjustmentStatus.Pending &&
                        r.OutputCommitment!.MemberOrchardId == orchardId && r.OutputCommitment.SupplyRequestItemId == a.SupplyRequestItemId &&
                        r.OutputCommitment.DeletedAt == null)
                    .Select(r => (decimal?)r.RequestedQuantity).FirstOrDefault(),
                a.RowVersion)
            {
                MemberPurchasePrice = a.SupplyRequestItem.MemberPurchasePrice, DowngradedMemberPrice = a.SupplyRequestItem.DowngradedMemberPrice,
                ServiceFeePerUnit = a.SupplyRequestItem.ServiceFeePerUnit,
                DeliveredQuantity = db.DeliveryLots.Where(l => l.MemberOrchardId == orchardId && l.SupplyRequestItemId == a.SupplyRequestItemId &&
                    l.Status != DeliveryLotStatus.Cancelled).Sum(l => (decimal?)l.DeliveredQuantity) ?? 0m,
                InspectedAcceptedQuantity = db.DeliveryLots.Where(l => l.MemberOrchardId == orchardId && l.SupplyRequestItemId == a.SupplyRequestItemId &&
                    l.Status == DeliveryLotStatus.Inspected).Sum(l => l.AcceptedQuantity) ?? 0m,
                ContractOpen = a.SupplyRequestItem.ContractItem.OutputContract.Status == OutputContractStatus.Open
            })
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ContractAllocationResponse>?> ListContractAllocationsAsync(Guid contractId, DateOnly today, CancellationToken ct)
    {
        if (!await db.OutputContracts.AsNoTracking().AnyAsync(c => c.Id == contractId, ct))
        {
            return null;
        }
        return await db.ContractAllocations.AsNoTracking()
            .Where(a => a.SupplyRequestItem!.ContractItem!.OutputContractId == contractId)
            .OrderBy(a => a.SupplyRequestItem!.OrchardSupplyRequest!.RequestCode).ThenBy(a => a.MemberOrchard!.OrchardName).ThenBy(a => a.Id)
            .Select(a => new ContractAllocationResponse(a.Id, a.SupplyRequestItemId, a.SupplyRequestItem!.ContractItemId, a.MemberOrchardId,
                a.AllocatedQuantity, a.AcceptedQuantity, a.ResponseStatus, a.ResponseDeadline,
                a.ResponseStatus == OfferResponseStatus.Pending && a.ResponseDeadline < today, a.DeclineReason,
                db.DeliveryLots.Where(l => l.MemberOrchardId == a.MemberOrchardId && l.SupplyRequestItemId == a.SupplyRequestItemId &&
                        l.SupplementaryRequestId == null && l.Status != DeliveryLotStatus.Cancelled)
                    .Sum(l => (decimal?)(l.Status == DeliveryLotStatus.Inspected ? l.AcceptedQuantity ?? 0m
                        : l.Status == DeliveryLotStatus.Received ? l.ReceivedQuantity ?? l.DeliveredQuantity : l.DeliveredQuantity)) ?? 0m))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<CommitmentAdjustmentResponse>?> ListContractAdjustmentsAsync(Guid contractId, CancellationToken ct)
    {
        if (!await db.OutputContracts.AsNoTracking().AnyAsync(c => c.Id == contractId, ct))
        {
            return null;
        }
        return await db.CommitmentAdjustmentRequests.AsNoTracking()
            .Where(r => r.OutputCommitment!.SupplyRequestItem!.ContractItem!.OutputContractId == contractId)
            .OrderBy(r => r.Status).ThenByDescending(r => r.CreatedAt)
            .Select(r => new CommitmentAdjustmentResponse(r.Id, r.OutputCommitmentId, r.OutputCommitment!.MemberOrchardId,
                r.OutputCommitment.MemberOrchard!.OrchardName, r.OutputCommitment.SupplyRequestItemId,
                r.OutputCommitment.SupplyRequestItem!.ContractItem!.Unit!.Code, r.PreviousQuantity, r.RequestedQuantity, r.Reason, r.Status,
                r.CreatedAt, r.DecidedAt, r.DecisionNote, r.RowVersion))
            .ToListAsync(ct);
    }
}

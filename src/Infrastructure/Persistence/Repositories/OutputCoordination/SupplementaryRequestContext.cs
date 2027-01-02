using HQSCare.Application.Features.SupplementaryRequests;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class SupplementaryRequestContext(ApplicationDbContext db) : ISupplementaryRequestContext, ISupplementaryRequestRepository
{
    public async Task<SupplementaryItemContext?> LoadAsync(Guid contractId, Guid itemId, IReadOnlyList<Guid> orchardIds, CancellationToken ct)
    {
        var item = await db.ContractItems.Include(i => i.OutputContract).SingleOrDefaultAsync(i => i.Id == itemId && i.OutputContractId == contractId, ct);
        if (item?.OutputContract is null) { return null; }
        var owners = await AllocationPreviewService.Available(db).Where(o => orchardIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OwnerId!.Value, ct);
        var unavailable = (await db.MemberOrchards.AsNoTracking().Where(o => orchardIds.Contains(o.Id)).Select(o => o.Id).ToListAsync(ct))
            .Where(id => !owners.ContainsKey(id)).ToHashSet();
        var accepted = await db.DeliveryLots.Where(l => l.SupplyRequestItem!.ContractItemId == itemId && l.Status == DeliveryLotStatus.Inspected)
            .SumAsync(l => l.AcceptedQuantity, ct) ?? 0m;
        var reservations = await db.SupplementaryRequests.AsNoTracking().Where(s => s.ContractItemId == itemId)
            .Select(s => new SupplementaryReservationData(s.AdditionalQuantity,
                db.DeliveryLots.Where(l => l.SupplementaryRequestId == s.Id && l.Status != DeliveryLotStatus.Cancelled).Sum(l => (decimal?)l.DeliveredQuantity) ?? 0m,
                db.DeliveryLots.Where(l => l.SupplementaryRequestId == s.Id &&
                    (l.Status == DeliveryLotStatus.Delivered || l.Status == DeliveryLotStatus.Received)).Sum(l => (decimal?)l.DeliveredQuantity) ?? 0m,
                // AMENDMENT-v0.8 B3: a declined request, or one left unanswered past its response deadline, holds nothing.
                s.ResponseStatus == OfferResponseStatus.Declined ? DateOnly.MinValue
                    : s.ResponseStatus == OfferResponseStatus.Pending && s.ResponseDeadline < s.DeliveryDeadline ? s.ResponseDeadline!.Value
                    : s.DeliveryDeadline,
                s.Id, s.Status == SupplementaryRequestStatus.Open)).ToListAsync(ct);
        return new SupplementaryItemContext(item, item.OutputContract, accepted, reservations, owners, unavailable);
    }
    public Task<SupplementaryRequest?> GetForChangeAsync(Guid contractId, Guid id, CancellationToken ct) =>
        db.SupplementaryRequests.AsTracking()
            .Include(request => request.ContractItem).ThenInclude(item => item!.OutputContract)
            .Include(request => request.ContractItem).ThenInclude(item => item!.Unit)
            .Include(request => request.MemberOrchard)
            .Include(request => request.DeliveryLots)
            .SingleOrDefaultAsync(request => request.Id == id && request.ContractItem!.OutputContractId == contractId, ct);
    public Task AddRangeAsync(IReadOnlyList<SupplementaryRequest> requests, CancellationToken ct) => db.SupplementaryRequests.AddRangeAsync(requests, ct);
}

using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Application.Features.DeliveryLots.DTOs;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class DeliveryLotQueries(ApplicationDbContext db) : IDeliveryLotQueries
{
    public async Task<HQSCare.Application.Common.Models.PaginatedList<DeliveryLotDetailDto>> GetPagedAsync(Guid actorId, bool representative,
        HQSCare.Domain.Enums.DeliveryLotStatus? status, Guid? itemId, Guid? orchardId, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = db.DeliveryLots.AsNoTracking().Where(l => (representative || l.MemberOrchard!.OwnerId == actorId) &&
            (status == null || l.Status == status) && (itemId == null || l.SupplyRequestItem!.ContractItemId == itemId) &&
            (orchardId == null || l.MemberOrchardId == orchardId));
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(l => l.DeliveredAt).ThenBy(l => l.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(l => new DeliveryLotDetailDto(l.Id, l.LotCode, l.MemberOrchardId, l.SupplyRequestItemId, l.CropSeasonId,
                l.ZoneId, l.HarvestRecordId, l.SupplementaryRequestId, l.DeliveryDate, l.DeliveredQuantity, l.DeliveryInformation,
                l.DeliveredAt, l.Status, l.AcceptedQuantity, l.RejectedQuantity, l.QualityResult, l.Grade, l.RejectionReason,
                l.InspectedAt, l.InspectedBy, l.DeliveryTripReference, l.CancellationReason, l.CancelledAt, l.RowVersion)).ToListAsync(ct);
        return new HQSCare.Application.Common.Models.PaginatedList<DeliveryLotDetailDto>(items, count, pageNumber, pageSize);
    }

    public Task<DeliveryLotDetailDto?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct) =>
        db.DeliveryLots.AsNoTracking().Where(l => l.Id == id && (representative || l.MemberOrchard!.OwnerId == actorId))
            .Select(l => new DeliveryLotDetailDto(l.Id, l.LotCode, l.MemberOrchardId, l.SupplyRequestItemId, l.CropSeasonId,
                l.ZoneId, l.HarvestRecordId, l.SupplementaryRequestId, l.DeliveryDate, l.DeliveredQuantity, l.DeliveryInformation,
                l.DeliveredAt, l.Status, l.AcceptedQuantity, l.RejectedQuantity, l.QualityResult, l.Grade, l.RejectionReason,
                l.InspectedAt, l.InspectedBy, l.DeliveryTripReference, l.CancellationReason, l.CancelledAt, l.RowVersion)).SingleOrDefaultAsync(ct);
}

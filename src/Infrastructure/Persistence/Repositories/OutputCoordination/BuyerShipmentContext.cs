using HQSCare.Application.Features.BuyerShipments;
using HQSCare.Application.Features.BuyerShipments.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

// AMENDMENT-v0.9 §2, §3 (UC-095, UC-096).
internal sealed class BuyerShipmentContext(ApplicationDbContext db) : IBuyerShipmentContext
{
    public async Task<IReadOnlyList<ShipmentLotContext>> GetLotsAsync(Guid contractId, IReadOnlyList<Guid> lotIds, CancellationToken ct) =>
        await db.DeliveryLots.AsNoTracking()
            .Where(l => lotIds.Contains(l.Id) && l.Status == DeliveryLotStatus.Inspected && l.SupplyRequestItem!.ContractItem!.OutputContractId == contractId)
            .Select(l => new ShipmentLotContext(l.Id, l.LotCode, l.SupplyRequestItem!.ContractItemId, l.AcceptedQuantity ?? 0m,
                db.BuyerShipmentLines.Where(s => s.DeliveryLotId == l.Id).Sum(s => (decimal?)s.Quantity) ?? 0m, l.DeliveryDate, l.ReceivedAt))
            .ToListAsync(ct);

    public Task<bool> CodeExistsAsync(Guid contractId, string shipmentCode, CancellationToken ct) =>
        db.BuyerShipments.AsNoTracking().AnyAsync(s => s.OutputContractId == contractId && s.ShipmentCode == shipmentCode, ct);

    public async Task AddAsync(BuyerShipment shipment, CancellationToken ct) => await db.BuyerShipments.AddAsync(shipment, ct);

    public Task<BuyerShipment?> GetAsync(Guid contractId, Guid shipmentId, CancellationToken ct) =>
        db.BuyerShipments.AsSplitQuery().Include(s => s.Lines).Include(s => s.Returns).ThenInclude(r => r.Lines)
            .SingleOrDefaultAsync(s => s.Id == shipmentId && s.OutputContractId == contractId, ct);

    public async Task<IReadOnlyList<ShippedLotOwner>> GetLineOwnersAsync(Guid shipmentId, CancellationToken ct) =>
        await db.BuyerShipmentLines.AsNoTracking().Where(l => l.BuyerShipmentId == shipmentId)
            .Select(l => new ShippedLotOwner(l.Id, l.DeliveryLotId, l.DeliveryLot!.LotCode, l.DeliveryLot.SupplyRequestItem!.ContractItemId,
                l.DeliveryLot.SupplyRequestItem.ContractItem!.Unit!.Code, l.DeliveryLot.MemberOrchard!.OwnerId))
            .ToListAsync(ct);

    public async Task<ShipmentProposalResponse?> ProposeAsync(Guid contractId, CancellationToken ct)
    {
        if (!await db.OutputContracts.AsNoTracking().AnyAsync(c => c.Id == contractId, ct))
        {
            return null;
        }
        var items = await db.ContractItems.AsNoTracking().Where(i => i.OutputContractId == contractId).OrderBy(i => i.Id).ToListAsync(ct);
        var lots = await db.DeliveryLots.AsNoTracking()
            .Where(l => l.Status == DeliveryLotStatus.Inspected && l.SupplyRequestItem!.ContractItem!.OutputContractId == contractId)
            .Select(l => new { l.Id, l.LotCode, l.MemberOrchardId, l.MemberOrchard!.OrchardName, l.Grade, l.DeliveryDate, l.ReceivedAt, l.SupplyRequestItem!.ContractItemId,
                Accepted = l.AcceptedQuantity ?? 0m,
                Shipped = db.BuyerShipmentLines.Where(s => s.DeliveryLotId == l.Id).Sum(s => (decimal?)s.Quantity) ?? 0m }).ToListAsync(ct);
        var quotas = await OrchardQuotas.LoadAsync(db, contractId, ct);
        return new ShipmentProposalResponse(items.Select(item =>
        {
            var own = lots.Where(l => l.ContractItemId == item.Id).ToArray();
            var remaining = Math.Max(0m, item.RequiredQuantity - item.QuantityDeliveredToBuyer);
            var shippable = own.Where(l => l.Accepted > l.Shipped).ToArray();
            var proposed = ShipmentPlanner.Propose(remaining,
                shippable.Select(l => new ShippableLot(l.Id, l.LotCode, l.MemberOrchardId, l.DeliveryDate, l.Accepted - l.Shipped)).ToArray(),
                own.Select(l => l.MemberOrchardId).Distinct().ToDictionary(id => id, id =>
                {
                    var quota = quotas.GetValueOrDefault((item.Id, id)) ?? new OrchardQuota(0m, 0m);
                    return new OrchardShipmentQuota(Math.Max(0m, quota.Total - own.Where(l => l.MemberOrchardId == id).Sum(l => l.Shipped)), quota.Allocated);
                }));
            return new ShipmentProposalItemResponse(item.Id, item.RequiredQuantity, item.TolerancePercent, item.QuantityDeliveredToBuyer, remaining,
                shippable.OrderBy(l => l.DeliveryDate).ThenBy(l => l.LotCode, StringComparer.Ordinal)
                    .Select(l => new ShipmentProposalLineResponse(l.Id, l.LotCode, l.OrchardName, l.Grade, l.DeliveryDate, l.Accepted - l.Shipped, proposed[l.Id])
                    {
                        ArrivedOn = LotArrival.On(l.DeliveryDate, l.ReceivedAt)
                    })
                    .ToArray());
        }).ToArray());
    }

    public async Task<IReadOnlyList<BuyerShipmentResponse>?> ListAsync(Guid contractId, CancellationToken ct)
    {
        if (!await db.OutputContracts.AsNoTracking().AnyAsync(c => c.Id == contractId, ct))
        {
            return null;
        }
        return await db.BuyerShipments.AsNoTracking().AsSplitQuery().Where(s => s.OutputContractId == contractId)
            .OrderByDescending(s => s.ShipmentDate).ThenByDescending(s => s.CreatedAt).ThenBy(s => s.Id)
            .Select(s => new BuyerShipmentResponse(s.Id, s.ShipmentCode, s.ShipmentDate, s.Note, s.CreatedAt,
                s.Lines.OrderBy(l => l.DeliveryLot!.LotCode).Select(l => new BuyerShipmentLineResponse(l.Id, l.DeliveryLotId, l.DeliveryLot!.LotCode,
                    l.DeliveryLot.SupplyRequestItem!.ContractItemId, l.DeliveryLot.MemberOrchardId, l.DeliveryLot.MemberOrchard!.OrchardName,
                    l.DeliveryLot.Grade, l.Quantity,
                    db.BuyerReturnLines.Where(r => r.BuyerShipmentLineId == l.Id).Sum(r => (decimal?)r.Quantity) ?? 0m)).ToList(),
                s.Returns.OrderByDescending(r => r.CreatedAt).Select(r => new BuyerReturnResponse(r.Id, r.ReturnDate, r.ReasonGroup, r.Note, r.CreatedAt,
                    r.Lines.Select(l => new BuyerReturnLineResponse(l.BuyerShipmentLineId, l.Quantity)).ToList())).ToList(),
                db.Set<Attachment>().Where(a => a.EntityType == nameof(BuyerShipment) && a.EntityId == s.Id).OrderBy(a => a.UploadedAt)
                    .Select(a => new ShipmentDocumentResponse(a.Id, a.FileName, a.ContentType)
                    {
                        RemovedAt = db.ContractDocumentRemovals.Where(r => r.AttachmentId == a.Id).Select(r => (DateTimeOffset?)r.RemovedAt).FirstOrDefault(),
                        RemovalReason = db.ContractDocumentRemovals.Where(r => r.AttachmentId == a.Id).Select(r => r.Reason).FirstOrDefault()
                    }).ToList()))
            .ToListAsync(ct);
    }
}

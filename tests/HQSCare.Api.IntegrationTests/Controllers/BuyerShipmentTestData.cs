using HQSCare.Application.Common.Time;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

// AMENDMENT-v0.9 §4: completion and closing read what was shipped, so older flows ship their inspected lots first.
internal static class BuyerShipmentTestData
{
    // Ships accepted quantity of one contract item, lot by lot, without going through the API.
    public static async Task ShipAsync(ApplicationDbContext db, Guid contractItemId, decimal quantity)
    {
        var item = await db.ContractItems.SingleAsync(i => i.Id == contractItemId);
        var lots = await db.DeliveryLots.Where(l => l.SupplyRequestItem!.ContractItemId == contractItemId && l.Status == DeliveryLotStatus.Inspected)
            .OrderBy(l => l.LotCode).ToListAsync();
        var left = quantity;
        var lines = new List<BuyerShipmentLot>();
        foreach (var lot in lots)
        {
            var part = Math.Min(left, lot.AcceptedQuantity!.Value);
            if (part > 0m)
            {
                lines.Add(new BuyerShipmentLot(lot.Id, lot.LotCode, part, lot.AcceptedQuantity.Value));
                left -= part;
            }
        }
        Assert.That(left, Is.Zero, "The item has not enough accepted quantity to ship.");
        var today = TimeProvider.System.GetVietnamToday();
        db.Add(BuyerShipment.Create(item.OutputContractId, $"GH-{Guid.NewGuid():N}"[..30], today, null, lines, today).Value);
        item.RecordShipment(quantity);
        await db.SaveChangesAsync();
    }
}

using HQSCare.Application.Features.OutputContracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OutputContractCompletionReads(ApplicationDbContext db) : IOutputContractCompletionReads
{
    public async Task<OutputContractCompletionState> GetStateAsync(Guid contractId, CancellationToken ct)
    {
        // Same accepted definition as the fulfillment summary: inspected lots only (GBR-29).
        var lots = db.DeliveryLots.AsNoTracking().Where(l => l.SupplyRequestItem!.ContractItem!.OutputContractId == contractId);
        var accepted = await lots.Where(l => l.Status == DeliveryLotStatus.Inspected)
            .GroupBy(l => l.SupplyRequestItem!.ContractItemId)
            .Select(g => new { ItemId = g.Key, Total = g.Sum(l => l.AcceptedQuantity) ?? 0m })
            .ToDictionaryAsync(x => x.ItemId, x => x.Total, ct);
        // AMENDMENT-v0.7: weighed lots still await inspection.
        var pending = await lots.AnyAsync(l => l.Status == DeliveryLotStatus.Delivered || l.Status == DeliveryLotStatus.Received, ct);
        // Cancelled lots never block cancelling the contract (GBR-125, proposal §1).
        var any = pending || await lots.AnyAsync(l => l.Status != DeliveryLotStatus.Cancelled, ct);
        return new OutputContractCompletionState(accepted, pending, any);
    }
}

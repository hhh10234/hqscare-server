using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class DeliveryLotRepository(ApplicationDbContext context)
    : IDeliveryLotRepository
{
    public async Task<DeliveryLot?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.DeliveryLots
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<DeliveryLot?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.DeliveryLots
            .Include(x => x.MemberOrchard)
            .Include(x => x.SupplyRequestItem)
                .ThenInclude(i => i!.ContractItem)
            .Include(x => x.CropSeason)
            .Include(x => x.Zone)
            .Include(x => x.HarvestRecord)
            .Include(x => x.SupplementaryRequest)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task AddAsync(DeliveryLot lot, CancellationToken ct = default)
    {
        await context.DeliveryLots.AddAsync(lot, ct);
    }
}

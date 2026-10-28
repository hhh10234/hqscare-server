using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class SupplierDeliveryRepository(ApplicationDbContext context)
    : ISupplierDeliveryRepository
{
    public async Task<SupplierDelivery?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.SupplierDeliveries
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<SupplierDelivery?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.SupplierDeliveries
            .Include(x => x.SupplierDeliveryLines)
                .ThenInclude(l => l.CampaignItem)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task AddAsync(SupplierDelivery delivery, CancellationToken ct = default)
    {
        await context.SupplierDeliveries.AddAsync(delivery, ct);
    }
}

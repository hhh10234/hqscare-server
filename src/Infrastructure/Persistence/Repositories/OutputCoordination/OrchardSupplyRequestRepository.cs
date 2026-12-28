using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OrchardSupplyRequestRepository(ApplicationDbContext context)
    : IOrchardSupplyRequestRepository
{
    public async Task<OrchardSupplyRequest?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.OrchardSupplyRequests
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<OrchardSupplyRequest?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.OrchardSupplyRequests
            .Include(x => x.SupplyRequestItems)
                .ThenInclude(i => i.ContractItem)
            .Include(x => x.SupplyRequestItems)
                .ThenInclude(i => i.OutputCommitments)
            .Include(x => x.SupplyRequestItems)
                .ThenInclude(i => i.ContractAllocations)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public void Remove(OrchardSupplyRequest request)
    {
        context.RemoveRange(request.SupplyRequestItems);
        context.OrchardSupplyRequests.Remove(request);
    }

    public void MarkUpdated(OrchardSupplyRequest request) =>
        context.Entry(request).Property(x => x.Notes).IsModified = true;

    public async Task AddAsync(OrchardSupplyRequest request, CancellationToken ct = default)
    {
        await context.OrchardSupplyRequests.AddAsync(request, ct);
    }
}

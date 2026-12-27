using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OutputContractRepository(ApplicationDbContext context)
    : IOutputContractRepository
{
    public async Task<OutputContract?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.OutputContracts
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<OutputContract?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.OutputContracts
            .Include(x => x.ContractItems)
                .ThenInclude(i => i.FruitType)
            .Include(x => x.ContractItems)
                .ThenInclude(i => i.Variety)
            .Include(x => x.ContractItems)
                .ThenInclude(i => i.Unit)
            .Include(x => x.ContractItems)
                .ThenInclude(i => i.DeliveryTranches)
            .Include(x => x.OrchardSupplyRequests)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task AddAsync(OutputContract contract, CancellationToken ct = default)
    {
        await context.OutputContracts.AddAsync(contract, ct);
    }
}

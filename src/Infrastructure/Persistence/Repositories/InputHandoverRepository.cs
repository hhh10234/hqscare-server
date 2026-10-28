using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InputHandoverRepository(ApplicationDbContext context)
    : IInputHandoverRepository
{
    public async Task<InputHandover?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InputHandovers
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<InputHandover?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InputHandovers
            .Include(x => x.InputHandoverLines)
                .ThenInclude(l => l.CampaignItem)
            .Include(x => x.MemberOrchard)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task AddAsync(InputHandover handover, CancellationToken ct = default)
    {
        await context.InputHandovers.AddAsync(handover, ct);
    }
}

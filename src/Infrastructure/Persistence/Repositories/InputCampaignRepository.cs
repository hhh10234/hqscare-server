using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InputCampaignRepository(ApplicationDbContext context)
    : IInputCampaignRepository
{
    public async Task<InputCampaign?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InputCampaigns
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<InputCampaign?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.InputCampaigns
            .Include(x => x.CampaignItems)
                .ThenInclude(i => i.InputProduct)
            .Include(x => x.CampaignItems)
                .ThenInclude(i => i.Unit)
            .Include(x => x.InputDemands)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task AddAsync(InputCampaign campaign, CancellationToken ct = default)
    {
        await context.InputCampaigns.AddAsync(campaign, ct);
    }
}

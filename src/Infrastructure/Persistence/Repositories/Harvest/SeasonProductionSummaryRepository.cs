using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class SeasonProductionSummaryRepository(ApplicationDbContext context)
    : ISeasonProductionSummaryRepository
{
    public async Task<SeasonProductionSummary?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.SeasonProductionSummaries
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<SeasonProductionSummary?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.SeasonProductionSummaries
            .Include(x => x.CropSeason)
            .Include(x => x.PublishedByUser)
            .Include(x => x.SummaryGrades)
                .ThenInclude(g => g.HarvestGrade)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<SeasonProductionSummary?> GetByCropSeasonIdAsync(Guid cropSeasonId, CancellationToken ct = default)
    {
        return await context.SeasonProductionSummaries
            .Include(x => x.SummaryGrades)
            .FirstOrDefaultAsync(x => x.CropSeasonId == cropSeasonId, ct);
    }

    public async Task<bool> ExistsForCropSeasonAsync(Guid cropSeasonId, CancellationToken ct = default)
    {
        return await context.SeasonProductionSummaries
            .AnyAsync(x => x.CropSeasonId == cropSeasonId, ct);
    }

    public async Task AddAsync(SeasonProductionSummary summary, CancellationToken ct = default)
    {
        await context.SeasonProductionSummaries.AddAsync(summary, ct);
    }
}

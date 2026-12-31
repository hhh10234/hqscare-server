using HQSCare.Application.Features.CropSeasons;
using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OpeningLedger(ApplicationDbContext context) : IOpeningLedger
{
    public Task<SeasonOperation?> FindAsync(Guid key, CancellationToken ct) =>
        context.Set<SeasonOperation>().AsNoTracking().SingleOrDefaultAsync(o => o.RequestId == key, ct);

    public void Add(SeasonOperation operation) => context.Set<SeasonOperation>().Add(operation);
}

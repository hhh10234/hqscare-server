using HQSCare.Application.Features.InputCoordination;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ExpiredInputCampaigns(ApplicationDbContext context) : IExpiredInputCampaigns
{
    public async Task<IReadOnlyList<Guid>> GetBatchAsync(DateOnly today, CancellationToken ct) =>
        await context.InputCampaigns.AsNoTracking().Where(c => c.Status == InputCampaignStatus.Open && c.RegistrationDeadline < today)
            .OrderBy(c => c.RegistrationDeadline).ThenBy(c => c.Id).Take(100).Select(c => c.Id).ToListAsync(ct);
}

using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed class PhiDecisionAudit(IServiceScopeFactory scopeFactory) : IPhiDecisionAudit
{
    public async Task RecordDenialAsync(ChangeHistory history, CancellationToken ct)
    {
        // A denied command's tracked business changes are discarded by its request transaction.
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await context.ChangeHistories.AddAsync(history, ct);
        await context.SaveChangesAsync(ct);
    }
}

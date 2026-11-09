using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed record PendingSecurityOperation(
    Guid Id,
    Guid TargetUserId,
    SecurityOperationType Type,
    DateTimeOffset RevocationCutoff,
    SecurityOperationState RevocationState,
    SecurityOperationState UnlockState,
    DateTimeOffset? RevocationDispatchedAt,
    DateTimeOffset? UnlockDispatchedAt,
    string Username);

internal sealed class SecurityOperationReconciliationQueries(
    ApplicationDbContext context, IOptions<SecurityOperationOptions> options)
{
    public async Task<IReadOnlyList<PendingSecurityOperation>> FindPageAsync(
        Guid? afterId, DateTimeOffset deadline, int batchSize, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(batchSize, 200);
        context.Database.SetCommandTimeout(TimeSpan.FromSeconds(options.Value.SqlCommandTimeoutSeconds));
        var operations = context.SecurityOperations.AsNoTracking().Where(o =>
            o.RevocationState == SecurityOperationState.Unknown
            || o.UnlockState == SecurityOperationState.Unknown
            || (o.RevocationState == SecurityOperationState.DispatchStarted && o.RevocationDispatchedAt <= deadline)
            || (o.UnlockState == SecurityOperationState.DispatchStarted && o.UnlockDispatchedAt <= deadline));
        if (afterId.HasValue)
        {
            operations = operations.Where(o => o.Id.CompareTo(afterId.Value) > 0);
        }

        // Include soft-deleted targets only to verify historical receipt binding, never to authorize a new mutation.
        return await (from operation in operations
                      join user in context.Users.IgnoreQueryFilters().AsNoTracking() on operation.TargetUserId equals user.Id
                      orderby operation.Id
                      select new PendingSecurityOperation(
                          operation.Id, operation.TargetUserId, operation.Type, operation.RevocationCutoff,
                          operation.RevocationState, operation.UnlockState,
                          operation.RevocationDispatchedAt, operation.UnlockDispatchedAt, user.Username))
            .Take(batchSize).ToListAsync(ct);
    }
}

using System.Linq.Expressions;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Persistence.Repositories;

// Each durable checkpoint owns its context; request-tracked business changes cannot leak into its commit.
internal sealed class SecurityOperationStore(
    IServiceScopeFactory scopeFactory,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IOptions<SecurityOperationOptions> options) : ISecurityOperationStore
{
    private static readonly Expression<Func<SecurityOperation, SecurityOperationSnapshot>> _snapshot = operation => new(
        operation.Id, operation.ActorId, operation.TargetUserId, operation.Type, operation.Fingerprint,
        operation.CreatedAt, operation.RevocationCutoff, operation.BusinessCommittedAt,
        operation.RevocationState, operation.UnlockState,
        operation.RevocationDispatchedAt, operation.UnlockDispatchedAt, operation.RowVersion);

    public async Task<SecurityOperationSnapshot?> FindAsync(Guid operationId, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await context.SecurityOperations.AsNoTracking().Where(o => o.Id == operationId)
            .Select(_snapshot).SingleOrDefaultAsync(ct);
    }

    public async Task<(bool Created, SecurityOperationSnapshot Operation)> RecordIntentAsync(
        Guid operationId,
        Guid targetUserId,
        SecurityOperationType type,
        string fingerprint,
        string reason,
        CancellationToken ct)
    {
        var actorId = currentUser.Id;
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var existing = await context.SecurityOperations.AsNoTracking().Where(o => o.Id == operationId)
            .Select(_snapshot).SingleOrDefaultAsync(ct);
        if (existing is not null)
        {
            return (false, existing);
        }

        var now = timeProvider.GetUtcNow();
        var operation = SecurityOperation.Create(operationId, actorId, targetUserId, type, fingerprint, reason, now);
        var step = type == SecurityOperationType.Unlock ? SecurityOperationStep.Unlock : SecurityOperationStep.Revocation;
        context.SecurityOperations.Add(operation);
        context.SecurityOperationEvents.Add(SecurityOperationEvent.Create(operationId, step, SecurityOperationState.IntentRecorded, now));
        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception) when (IsOperationKeyCollision(exception))
        {
            // A competing request committed the same global key. Binding is checked by the coordinator, not exposed as success here.
            var winner = await FindAsync(operationId, ct)
                ?? throw new InvalidOperationException("The competing security operation could not be read.", exception);
            return (false, winner);
        }

        return (true, await context.SecurityOperations.AsNoTracking().Where(o => o.Id == operationId)
            .Select(_snapshot).SingleAsync(ct));
    }

    public async Task<bool> TryClaimAsync(
        Guid operationId, SecurityOperationStep step, byte[] originalRowVersion, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.Database.SetCommandTimeout(TimeSpan.FromSeconds(options.Value.SqlCommandTimeoutSeconds));
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var operation = await context.SecurityOperations
            .FromSqlInterpolated($"SELECT * FROM [SecurityOperations] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {operationId}")
            .SingleOrDefaultAsync(ct);
        if (operation is null || !operation.RowVersion.AsSpan().SequenceEqual(originalRowVersion)
            || operation.GetState(step) != SecurityOperationState.IntentRecorded)
        {
            return false;
        }

        context.Entry(operation).Property(o => o.RowVersion).OriginalValue = originalRowVersion;
        context.SecurityOperationEvents.Add(operation.StartDispatch(step, timeProvider.GetUtcNow()));
        try
        {
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    public async Task<bool> RecordOutcomeAsync(
        Guid operationId, SecurityOperationStep step, SecurityOperationState outcome, CancellationToken ct)
    {
        if (outcome is not (SecurityOperationState.Applied or SecurityOperationState.NoChange
            or SecurityOperationState.Rejected or SecurityOperationState.Unknown))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome));
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.Database.SetCommandTimeout(TimeSpan.FromSeconds(options.Value.SqlCommandTimeoutSeconds));
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        var operation = await context.SecurityOperations
            .FromSqlInterpolated($"SELECT * FROM [SecurityOperations] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {operationId}")
            .SingleOrDefaultAsync(ct);
        if (operation is null)
        {
            return false;
        }

        var state = operation.GetState(step);
        if (state == outcome)
        {
            return true;
        }

        if (state is not (SecurityOperationState.DispatchStarted or SecurityOperationState.Unknown))
        {
            return false;
        }

        var now = timeProvider.GetUtcNow();
        context.SecurityOperationEvents.Add(operation.CompleteStep(step, outcome, now));
        if (outcome == SecurityOperationState.Applied)
        {
            var unlock = step == SecurityOperationStep.Unlock;
            context.ChangeHistories.Add(ChangeHistory.Create(
                entityType: "User",
                entityId: operation.TargetUserId,
                action: "StatusChange",
                changedFields: unlock
                    ? operation.Type == SecurityOperationType.ResetAccess ? "LoginAttemptState" : "LockoutStatus"
                    : "RevokedBefore",
                oldValues: unlock && operation.Type == SecurityOperationType.Unlock ? "{\"LockoutStatus\":\"Locked\"}" : null,
                newValues: unlock
                    ? operation.Type == SecurityOperationType.ResetAccess ? "{\"LoginAttemptState\":\"Cleared\"}" : "{\"LockoutStatus\":\"Unlocked\"}"
                    : "{\"Sessions\":\"Revoked\"}",
                reason: operation.Reason,
                changedBy: operation.ActorId,
                actorType: ActorType.User,
                changedAt: now,
                securityOperationId: operation.Id,
                securityOperationStep: unlock ? SecurityOperationHistoryStep.Unlock : SecurityOperationHistoryStep.Revocation));
        }

        try
        {
            // State, technical outcome and actual successful history are one SQL transaction.
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    private static bool IsOperationKeyCollision(DbUpdateException exception)
        => exception.InnerException is SqlException { Number: 2601 or 2627 } sqlException
            && sqlException.Message.Contains("'PK_SecurityOperations'", StringComparison.Ordinal)
            && exception.Entries.Any(e => e.Entity is SecurityOperation);
}

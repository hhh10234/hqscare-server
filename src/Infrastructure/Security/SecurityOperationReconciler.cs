using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence.Repositories;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Security;

internal sealed class SecurityOperationReconciler(
    SecurityOperationReconciliationQueries queries,
    RedisSecurityOperationReceipts receipts,
    ISecurityOperationStore store,
    TimeProvider timeProvider,
    IOptions<SecurityOperationOptions> options,
    ILogger<SecurityOperationReconciler> logger)
{
    public async Task<Guid?> RunPageAsync(Guid? afterId, CancellationToken ct)
    {
        var deadline = timeProvider.GetUtcNow().AddSeconds(-options.Value.CompletionBudgetSeconds);
        var pending = await queries.FindPageAsync(afterId, deadline, options.Value.BatchSize, ct);
        foreach (var operation in pending)
        {
            ct.ThrowIfCancellationRequested();
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(TimeSpan.FromSeconds(options.Value.CompletionBudgetSeconds));
            try
            {
                await ReconcileStepAsync(operation, SecurityOperationStep.Revocation,
                    operation.RevocationState, operation.RevocationDispatchedAt, deadline, budget.Token);
                await ReconcileStepAsync(operation, SecurityOperationStep.Unlock,
                    operation.UnlockState, operation.UnlockDispatchedAt, deadline, budget.Token);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // Receipt/SQL exceptions can carry provider data. Retain pending state and log correlation only.
                logger.LogWarning("Security operation reconciliation failed for {OperationId}", operation.Id);
            }
        }

        return pending.Count == options.Value.BatchSize ? pending[^1].Id : null;
    }

    private async Task ReconcileStepAsync(
        PendingSecurityOperation operation,
        SecurityOperationStep step,
        SecurityOperationState state,
        DateTimeOffset? dispatchedAt,
        DateTimeOffset deadline,
        CancellationToken ct)
    {
        if (state != SecurityOperationState.Unknown
            && (state != SecurityOperationState.DispatchStarted || !dispatchedAt.HasValue || dispatchedAt > deadline))
        {
            return;
        }

        var outcome = step == SecurityOperationStep.Revocation
            ? await receipts.ReadRevocationAsync(operation.Id, operation.TargetUserId, operation.RevocationCutoff, ct)
            : await receipts.ReadUnlockAsync(operation.Id, operation.TargetUserId, operation.Username,
                operation.Type == SecurityOperationType.ResetAccess, ct);
        if (outcome.HasValue)
        {
            await store.RecordOutcomeAsync(operation.Id, step, outcome.Value, ct);
        }
        else if (state == SecurityOperationState.DispatchStarted
            && await store.RecordOutcomeAsync(operation.Id, step, SecurityOperationState.Unknown, ct))
        {
            logger.LogWarning("Security operation receipt is missing for {OperationId} at {OperationStep}; outcome is Unknown",
                operation.Id, step);
        }
    }
}

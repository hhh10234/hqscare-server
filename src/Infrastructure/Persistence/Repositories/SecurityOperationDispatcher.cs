using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class SecurityOperationDispatcher(
    IServiceScopeFactory scopeFactory,
    ISecurityOperationStore store,
    ICurrentUser currentUser,
    IOptions<SecurityOperationOptions> options) : ISecurityOperationDispatcher
{
    public async Task<Result<SecurityOperationState>> DispatchAsync(
        Guid operationId, SecurityOperationStep operationStep, byte[]? originalTargetRowVersion, CancellationToken ct)
    {
        if (!currentUser.IsInRole(Roles.CooperativeRepresentative))
        {
            return Result.Failure<SecurityOperationState>(SecurityOperationErrors.NotAuthorized);
        }

        if (!Enum.IsDefined(operationStep))
        {
            throw new ArgumentOutOfRangeException(nameof(operationStep));
        }

        ct.ThrowIfCancellationRequested();
        var operation = await store.FindAsync(operationId, ct);
        if (operation is null || operation.ActorId != currentUser.Id)
        {
            return Result.Failure<SecurityOperationState>(SecurityOperationErrors.BindingConflict);
        }

        var state = operationStep == SecurityOperationStep.Unlock ? operation.UnlockState : operation.RevocationState;
        if (state != SecurityOperationState.IntentRecorded
            || (operationStep == SecurityOperationStep.Unlock && operation.Type == SecurityOperationType.ResetAccess
                && operation.BusinessCommittedAt is null))
        {
            return Result.Failure<SecurityOperationState>(SecurityOperationErrors.Pending);
        }

        // The credential commit has already advanced User.RowVersion before reset unlock.
        // Client concurrency belongs to revocation/business phases, not a comparison with that obsolete version.
        var requiresVersion = operationStep == SecurityOperationStep.Revocation;
        if (requiresVersion && originalTargetRowVersion is not { Length: 8 })
        {
            return Result.Failure<SecurityOperationState>(CommonErrors.ConcurrencyConflict);
        }

        if (!await store.TryClaimAsync(operation.Id, operationStep, operation.RowVersion, ct))
        {
            return Result.Failure<SecurityOperationState>(SecurityOperationErrors.Pending);
        }

        // Past the durable claim, disconnection cannot abandon completion indefinitely or authorize redispatch.
        ct.ThrowIfCancellationRequested();
        using var completion = new CancellationTokenSource(TimeSpan.FromSeconds(options.Value.CompletionBudgetSeconds));
        var completionToken = completion.Token;
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        context.Database.SetCommandTimeout(TimeSpan.FromSeconds(options.Value.SqlCommandTimeoutSeconds));
        await using var transaction = await context.Database.BeginTransactionAsync(completionToken);
        // Every scoped dispatcher locks only this target before persisting its own operation outcome.
        // SQL writers (including deactivate/login) must wait or lose their original row-version check.
        var target = await context.Users
            .FromSqlInterpolated($"SELECT * FROM [Users] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {operation.TargetUserId}")
            .SingleOrDefaultAsync(completionToken);
        Error? rejection = target is null ? UserErrors.NotFound(operation.TargetUserId)
            : target.Role != Roles.OrchardOwner ? UserErrors.CannotModifyNonOrchardOwner
            : requiresVersion && !target.RowVersion.AsSpan().SequenceEqual(originalTargetRowVersion)
                ? CommonErrors.ConcurrencyConflict
            : !target.IsActive ? UserErrors.AccountInactive
            : null;
        if (rejection is not null)
        {
            var recorded = await store.RecordOutcomeAsync(operation.Id, operationStep, SecurityOperationState.Rejected, completionToken);
            return Result.Failure<SecurityOperationState>(recorded ? rejection : SecurityOperationErrors.Pending);
        }

        var receipts = scope.ServiceProvider.GetRequiredService<RedisSecurityOperationReceipts>();
        var receiptTtl = TimeSpan.FromDays(options.Value.ReceiptTtlDays);
        var outcome = operationStep == SecurityOperationStep.Revocation
            ? await receipts.RevokeAsync(operation.Id, operation.TargetUserId, operation.RevocationCutoff, receiptTtl, completionToken)
            : await receipts.UnlockAsync(operation.Id, operation.TargetUserId, target!.Username,
                operation.Type == SecurityOperationType.ResetAccess, receiptTtl, completionToken);
        if (!await store.RecordOutcomeAsync(operation.Id, operationStep, outcome, completionToken))
        {
            return Result.Failure<SecurityOperationState>(SecurityOperationErrors.Pending);
        }

        await transaction.CommitAsync(completionToken);
        return Result.Success(outcome);
    }
}

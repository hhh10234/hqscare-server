using System.Data.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Persistence.Services;

/// <summary>
/// Enforces canonical relative SQL lock hierarchy ordering and maps sp_getapplock outcomes
/// (-1/-2/-3/-99) without automatic retries or unsafe diagnostic leakage.
/// </summary>
internal sealed class WorkerPortalLockCoordinator(
    IWorkerPortalTransactionFactory transactionFactory,
    ILogger<WorkerPortalLockCoordinator> logger)
{
    private const int AppLockTimeoutMilliseconds = 5000;

    public async Task<Result<T>> ExecuteAsync<T>(
        IReadOnlyList<WorkerPortalLockRequest> locks,
        Func<CancellationToken, Task<Result<T>>> action,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(locks);
        ArgumentNullException.ThrowIfNull(action);

        var distinctOrderedLocks = ValidateAndNormalizeOrder(locks);

        await using var session = await transactionFactory.BeginTransactionAsync(ct);
        var rolledBack = false;

        try
        {
            foreach (var lockRequest in distinctOrderedLocks)
            {
                var resourceName = BuildResourceName(lockRequest);
                var statusCode = await session.AcquireAppLockAsync(resourceName, AppLockTimeoutMilliseconds, ct);

                switch (statusCode)
                {
                    case 0:
                    case 1:
                        break;

                    case -1:
                        await SafeRollbackAsync(session);
                        rolledBack = true;
                        return Result.Failure<T>(WorkerPortalErrors.CoordinationUnavailable);

                    case -2:
                        await SafeRollbackAsync(session);
                        rolledBack = true;
                        return Result.Failure<T>(WorkerPortalErrors.CoordinationUnavailable);

                    case -3:
                        await SafeRollbackAsync(session);
                        rolledBack = true;
                        return Result.Failure<T>(CommonErrors.ConcurrencyConflict);

                    default:
                        logger.LogWarning(
                            "Application lock acquisition returned unexpected status code {StatusCode} for lock category {LockKind}.",
                            statusCode,
                            lockRequest.Kind);
                        await SafeRollbackAsync(session);
                        rolledBack = true;
                        return Result.Failure<T>(Error.Failure("Common.UnexpectedError", "An unexpected coordination error occurred."));
                }
            }

            var result = await action(ct);
            if (result.IsFailure)
            {
                await SafeRollbackAsync(session);
                rolledBack = true;
                return result;
            }

            try
            {
                await session.CommitAsync(ct);
                return result;
            }
            catch (Exception ex) when (ex is IOException or DbException or TimeoutException or InvalidOperationException)
            {
                logger.LogWarning(ex, "Worker portal transaction commit outcome is ambiguous.");
                return Result.Failure<T>(WorkerPortalErrors.CommitAmbiguous);
            }
        }
        catch
        {
            if (!rolledBack)
            {
                await SafeRollbackAsync(session);
            }

            throw;
        }
    }

    private static List<WorkerPortalLockRequest> ValidateAndNormalizeOrder(IReadOnlyList<WorkerPortalLockRequest> locks)
    {
        var normalized = new List<WorkerPortalLockRequest>(locks.Count);
        WorkerPortalLockRequest? previous = null;

        foreach (var current in locks)
        {
            if (previous is not null)
            {
                if (current.Kind < previous.Kind)
                {
                    throw new InvalidOperationException(
                        $"Worker portal lock order violation: '{previous.Kind}' cannot be acquired before '{current.Kind}'.");
                }

                if (current.Kind == previous.Kind)
                {
                    var cmp = current.ResourceId.CompareTo(previous.ResourceId);
                    if (cmp < 0)
                    {
                        throw new InvalidOperationException(
                            $"Worker portal same-category lock order violation for '{current.Kind}'.");
                    }

                    if (cmp == 0)
                    {
                        continue;
                    }
                }
            }

            normalized.Add(current);
            previous = current;
        }

        return normalized;
    }

    private static string BuildResourceName(WorkerPortalLockRequest request) => request.Kind switch
    {
        WorkerPortalLockResourceKind.GlobalStorageVolumeAccounting => "HQSCare:GlobalStorageVolumeAccounting",
        WorkerPortalLockResourceKind.CareTaskPhotoUpload => $"HQSCare:CareTask_PhotoUpload_{request.ResourceId:N}",
        WorkerPortalLockResourceKind.CareTaskSecurity => $"HQSCare:CareTask_Security_{request.ResourceId:N}",
        WorkerPortalLockResourceKind.WorkerRegistry => $"HQSCare:WorkerRegistry_{request.ResourceId:N}",
        WorkerPortalLockResourceKind.CareTaskCompletionDataset => $"HQSCare:CareTask_CompletionDataset_{request.ResourceId:N}",
        _ => throw new ArgumentOutOfRangeException(nameof(request), request.Kind, "Unsupported lock resource kind."),
    };

    private static async Task SafeRollbackAsync(IWorkerPortalTransactionSession session)
    {
        try
        {
            await session.RollbackAsync(CancellationToken.None);
        }
        catch
        {
            // Preserve primary coordination failure or exception.
        }
    }
}

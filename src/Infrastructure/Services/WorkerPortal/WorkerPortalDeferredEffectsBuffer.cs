using HQSCare.Application.Common.Interfaces;

namespace HQSCare.Infrastructure.Persistence.Services;

/// <summary>
/// Scope-bound deferred post-commit callback buffer flushed strictly after confirmed SQL commit
/// and cleared on failure, rollback, or CommitAmbiguous.
/// </summary>
internal sealed class WorkerPortalDeferredEffectsBuffer : IWorkerPortalDeferredEffectsBuffer
{
    private readonly List<Func<CancellationToken, Task>> _callbacks = [];

    public void EnqueuePostCommitCallback(Func<CancellationToken, Task> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        _callbacks.Add(callback);
    }

    public IReadOnlyList<Func<CancellationToken, Task>> Drain()
    {
        if (_callbacks.Count == 0)
        {
            return [];
        }

        var snapshot = _callbacks.ToArray();
        _callbacks.Clear();
        return snapshot;
    }

    public void Clear() => _callbacks.Clear();
}

using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

public sealed class CareTaskWorker : BaseEntity
{
    private CareTaskWorker()
    {
    }

    private CareTaskWorker(
        Guid id,
        Guid careTaskId,
        Guid workerId,
        DateTimeOffset joinedAt,
        DateTimeOffset? completedAt = null)
        : base(id)
    {
        CareTaskId = careTaskId;
        WorkerId = workerId;
        JoinedAt = joinedAt;
        CompletedAt = completedAt;
    }

    public Guid CareTaskId { get; private set; }

    public Guid WorkerId { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public CareTask? CareTask { get; private set; }

    public Worker? Worker { get; private set; }

    internal static CareTaskWorker Create(
        Guid careTaskId,
        Guid workerId,
        DateTimeOffset joinedAt)
    {
        return new CareTaskWorker(Guid.NewGuid(), careTaskId, workerId, joinedAt);
    }

    internal void MarkCompleted(DateTimeOffset completedAt)
    {
        CompletedAt = completedAt;
    }
}

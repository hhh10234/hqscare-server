namespace HQSCare.Application.Common.Interfaces;

public abstract record ActorContext(Guid SessionId)
{
    public static readonly ActorContext Anonymous = new AnonymousActorContext();

    public static UserActorContext User(Guid userId, Guid sessionId) => new(userId, sessionId);

    public static WorkerJoinActorContext WorkerJoin(Guid sessionId, Guid taskId, int generation) =>
        new(sessionId, taskId, generation);

    public static WorkerRecoveryActorContext WorkerRecovery(Guid sessionId, Guid requestId, Guid taskId, int generation) =>
        new(sessionId, requestId, taskId, generation);

    public static WorkerTaskActorContext WorkerTask(Guid workerId, Guid sessionId, Guid taskId, int generation) =>
        new(workerId, sessionId, taskId, generation);
}

public sealed record AnonymousActorContext() : ActorContext(Guid.Empty);

public sealed record UserActorContext(Guid UserId, Guid SessionId) : ActorContext(SessionId);

public sealed record WorkerJoinActorContext(Guid SessionId, Guid TaskId, int Generation) : ActorContext(SessionId);

public sealed record WorkerRecoveryActorContext(Guid SessionId, Guid RequestId, Guid TaskId, int Generation) : ActorContext(SessionId);

public sealed record WorkerTaskActorContext(Guid WorkerId, Guid SessionId, Guid TaskId, int Generation) : ActorContext(SessionId);

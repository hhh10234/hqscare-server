namespace HQSCare.Application.Features.WorkerPortal.Common;

public sealed record WorkerCompletionReadResult<T>(T Payload, string HistoryRowVersion);

public enum PublicationResolutionOutcome
{
    Unproven = 1,
    Committed = 2
}

public enum CleanupResolutionOutcome
{
    Unproven = 1,
    RetiredPendingPurge = 2,
    PurgedComplete = 3
}

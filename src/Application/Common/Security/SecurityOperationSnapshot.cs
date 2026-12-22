using HQSCare.Domain.Enums;

namespace HQSCare.Application.Common.Security;

public sealed record SecurityOperationSnapshot(
    Guid Id,
    Guid ActorId,
    Guid TargetUserId,
    SecurityOperationType Type,
    string Fingerprint,
    DateTimeOffset CreatedAt,
    DateTimeOffset RevocationCutoff,
    DateTimeOffset? BusinessCommittedAt,
    SecurityOperationState RevocationState,
    SecurityOperationState UnlockState,
    DateTimeOffset? RevocationDispatchedAt,
    DateTimeOffset? UnlockDispatchedAt,
    byte[] RowVersion);

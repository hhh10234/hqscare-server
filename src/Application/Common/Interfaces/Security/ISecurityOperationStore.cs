using HQSCare.Application.Common.Security;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Common.Interfaces;

public interface ISecurityOperationStore
{
    Task<SecurityOperationSnapshot?> FindAsync(Guid operationId, CancellationToken ct);

    Task<(bool Created, SecurityOperationSnapshot Operation)> RecordIntentAsync(
        Guid operationId,
        Guid targetUserId,
        SecurityOperationType type,
        string fingerprint,
        string reason,
        CancellationToken ct);

    Task<bool> TryClaimAsync(
        Guid operationId, SecurityOperationStep operationStep, byte[] originalRowVersion, CancellationToken ct);

    Task<bool> RecordOutcomeAsync(
        Guid operationId, SecurityOperationStep operationStep, SecurityOperationState outcome, CancellationToken ct);
}

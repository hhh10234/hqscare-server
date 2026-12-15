using HQSCare.Domain.Enums;

namespace HQSCare.Application.Common.Security;

public sealed record SecurityOperationRequest(
    Guid OperationId,
    Guid TargetUserId,
    SecurityOperationType Type,
    string Reason,
    byte[]? OriginalTargetRowVersion);

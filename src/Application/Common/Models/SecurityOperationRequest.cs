using HQSCare.Domain.Enums;

namespace HQSCare.Application.Common.Models;

public sealed record SecurityOperationRequest(
    Guid OperationId,
    Guid TargetUserId,
    SecurityOperationType Type,
    string Reason,
    byte[]? OriginalTargetRowVersion);

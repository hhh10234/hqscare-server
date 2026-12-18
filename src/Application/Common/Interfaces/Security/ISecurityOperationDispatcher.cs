using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Common.Interfaces;

public interface ISecurityOperationDispatcher
{
    Task<Result<SecurityOperationState>> DispatchAsync(
        Guid operationId, SecurityOperationStep operationStep, byte[]? originalTargetRowVersion, CancellationToken ct);
}

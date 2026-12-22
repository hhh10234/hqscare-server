using HQSCare.Application.Common.Security;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Interfaces;

public interface ISecurityOperationCoordinator
{
    Task<Result<SecurityOperationPreparation>> PrepareAsync(SecurityOperationRequest request, CancellationToken ct);
}

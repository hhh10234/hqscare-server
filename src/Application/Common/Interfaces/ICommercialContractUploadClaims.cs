using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Interfaces;

public interface ICommercialContractUploadClaims
{
    Task<Result> StageClaimsAsync(Guid contractId, IReadOnlyList<Guid> uploadIds,
        IReadOnlyDictionary<string, string> rowVersions, CancellationToken ct);
}

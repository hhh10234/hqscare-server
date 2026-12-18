using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.PhiEvidence.Common;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.PhiEvidence;

public interface IPhiEvidenceQueries
{
    Task<PhiEvidenceScope?> FindScopeAsync(Guid cropSeasonId, Guid? ownerId, CancellationToken ct);
    Task<PaginatedList<PhiEvidenceItemResponse>> GetPageAsync(Guid cropSeasonId, int pageNumber, int pageSize, CancellationToken ct);
    Task<PhiEvidenceDetailResponse?> GetDetailAsync(Guid cropSeasonId, Guid evidenceId, CancellationToken ct);
    Task LockRegionAsync(Guid zoneId, CancellationToken ct);
    Task<bool> HasProductAsync(Guid inputProductId, CancellationToken ct);
    Task<bool> CanSubstituteLotHarvestAsync(PhiEvidenceScope scope, Guid lotId, DateOnly harvestDate, CancellationToken ct);
    Task<bool> MatchesResourceAsync(PhiEvidenceScope scope, Guid resourceId, Guid? inputProductId, bool declaresNonPesticide, CancellationToken ct);
    Task<bool> HasResourceEvidenceAsync(Guid zoneId, Guid taskResourceId, PhiEvidenceKind kind, CancellationToken ct);
    Task<bool> MatchesLabelRevisionAsync(PhiEvidenceScope scope, Guid revisionId, Guid inputProductId, CancellationToken ct);
}

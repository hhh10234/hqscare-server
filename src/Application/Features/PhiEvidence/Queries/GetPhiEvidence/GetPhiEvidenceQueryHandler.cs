using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.PhiEvidence.Common;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.PhiEvidence.Queries.GetPhiEvidence;

internal sealed class GetPhiEvidenceQueryHandler(IPhiEvidenceQueries queries, ICurrentUser currentUser)
    : IRequestHandler<GetPhiEvidenceQuery, Result<PhiEvidenceDetailResponse>>
{
    public async Task<Result<PhiEvidenceDetailResponse>> Handle(GetPhiEvidenceQuery request, CancellationToken ct)
    {
        if (await PhiEvidenceScopeHelper.FindAuthorizedScopeAsync(queries, currentUser, request.CropSeasonId, ct) is null)
        {
            return Result.Failure<PhiEvidenceDetailResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        var evidence = await queries.GetDetailAsync(request.CropSeasonId, request.EvidenceId, ct);
        return evidence is null
            ? Result.Failure<PhiEvidenceDetailResponse>(PhiEvidenceErrors.NotFound(request.EvidenceId))
            : Result.Success(evidence);
    }
}

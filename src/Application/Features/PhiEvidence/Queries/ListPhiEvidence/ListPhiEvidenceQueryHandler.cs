using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.PhiEvidence.Common;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.PhiEvidence.Queries.ListPhiEvidence;

internal sealed class ListPhiEvidenceQueryHandler(IPhiEvidenceQueries queries, ICurrentUser currentUser)
    : IRequestHandler<ListPhiEvidenceQuery, Result<PaginatedList<PhiEvidenceItemResponse>>>
{
    public async Task<Result<PaginatedList<PhiEvidenceItemResponse>>> Handle(ListPhiEvidenceQuery request, CancellationToken ct)
    {
        if (await PhiEvidenceScopeHelper.FindAuthorizedScopeAsync(queries, currentUser, request.CropSeasonId, ct) is null)
        {
            return Result.Failure<PaginatedList<PhiEvidenceItemResponse>>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        return Result.Success(await queries.GetPageAsync(request.CropSeasonId, request.PageNumber, request.PageSize, ct));
    }
}

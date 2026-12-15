using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Varieties;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.HarvestGrades.Queries.GetHarvestGrades;

internal sealed class GetHarvestGradesQueryHandler(
    IOrchardQueries orchardQueries,
    IVarietyQueries varietyQueries,
    IHarvestGradeQueries gradeQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetHarvestGradesQuery, Result<IReadOnlyList<HarvestGradeResponse>>>
{
    public async Task<Result<IReadOnlyList<HarvestGradeResponse>>> Handle(
        GetHarvestGradesQuery request,
        CancellationToken ct)
    {
        // Harvest grades are private to the orchard owner; 404 avoids leaking orchard existence.
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<IReadOnlyList<HarvestGradeResponse>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (await varietyQueries.GetByIdAsync(request.VarietyId, ct) is null)
        {
            return Result.Failure<IReadOnlyList<HarvestGradeResponse>>(VarietyErrors.NotFound(request.VarietyId));
        }

        var grades = await gradeQueries.GetListAsync(request.OrchardId, request.VarietyId, request.Status, ct);
        return Result.Success(grades);
    }
}

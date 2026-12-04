using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestGrades.DTOs;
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
    : IRequestHandler<GetHarvestGradesQuery, Result<IReadOnlyList<HarvestGradeDto>>>
{
    public async Task<Result<IReadOnlyList<HarvestGradeDto>>> Handle(
        GetHarvestGradesQuery request,
        CancellationToken ct)
    {
        // Harvest grades are private to the orchard owner; 404 avoids leaking orchard existence.
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<IReadOnlyList<HarvestGradeDto>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (await varietyQueries.GetByIdAsync(request.VarietyId, ct) is null)
        {
            return Result.Failure<IReadOnlyList<HarvestGradeDto>>(VarietyErrors.NotFound(request.VarietyId));
        }

        var grades = await gradeQueries.GetListAsync(request.OrchardId, request.VarietyId, request.Status, ct);
        return Result.Success(grades);
    }
}

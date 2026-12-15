using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Varieties;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.HarvestGrades.Queries.GetHarvestGrade;

internal sealed class GetHarvestGradeQueryHandler(
    IOrchardQueries orchardQueries,
    IVarietyQueries varietyQueries,
    IHarvestGradeQueries gradeQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetHarvestGradeQuery, Result<HarvestGradeResponse>>
{
    public async Task<Result<HarvestGradeResponse>> Handle(
        GetHarvestGradeQuery request,
        CancellationToken ct)
    {
        // Harvest grades are private to the orchard owner; 404 avoids leaking orchard existence.
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<HarvestGradeResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (await varietyQueries.GetByIdAsync(request.VarietyId, ct) is null)
        {
            return Result.Failure<HarvestGradeResponse>(VarietyErrors.NotFound(request.VarietyId));
        }

        var grade = await gradeQueries.GetByIdAsync(request.OrchardId, request.VarietyId, request.GradeId, ct);
        if (grade is null)
        {
            return Result.Failure<HarvestGradeResponse>(HarvestGradeErrors.NotFound(request.GradeId));
        }

        return Result.Success(grade);
    }
}

using HQSCare.Application.Features.Varieties;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.HarvestGrades.Queries.GetGradeSuggestions;

internal sealed class GetGradeSuggestionsQueryHandler(IVarietyQueries varieties, IHarvestGradeQueries grades)
    : IRequestHandler<GetGradeSuggestionsQuery, Result<IReadOnlyList<string>>>
{
    public async Task<Result<IReadOnlyList<string>>> Handle(GetGradeSuggestionsQuery request, CancellationToken ct)
    {
        if (await varieties.GetByIdAsync(request.VarietyId, ct) is null)
        {
            return Result.Failure<IReadOnlyList<string>>(VarietyErrors.NotFound(request.VarietyId));
        }
        return Result.Success(await grades.GetNameSuggestionsAsync(request.VarietyId, ct));
    }
}

using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Varieties.Queries.GetVarietyNameOptions;

internal sealed class GetVarietyNameOptionsQueryHandler(IVarietyQueries queries)
    : IRequestHandler<GetVarietyNameOptionsQuery, Result<PaginatedList<VarietyNameOptionDto>>>
{
    public async Task<Result<PaginatedList<VarietyNameOptionDto>>> Handle(
        GetVarietyNameOptionsQuery request, CancellationToken cancellationToken) =>
        Result.Success(await queries.GetNameOptionsAsync(request.PageNumber, request.PageSize,
            request.SearchTerm, request.Status, request.FruitTypeId, cancellationToken));
}

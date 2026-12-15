using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Varieties.Queries.GetVarietyNameOptions;

internal sealed class GetVarietyNameOptionsQueryHandler(IVarietyQueries queries)
    : IRequestHandler<GetVarietyNameOptionsQuery, Result<PaginatedList<VarietyNameOptionResponse>>>
{
    public async Task<Result<PaginatedList<VarietyNameOptionResponse>>> Handle(
        GetVarietyNameOptionsQuery request, CancellationToken cancellationToken) =>
        Result.Success(await queries.GetNameOptionsAsync(request.PageNumber, request.PageSize,
            request.SearchTerm, request.Status, request.FruitTypeId, cancellationToken));
}

using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputProducts.Queries.GetInputProductCategories;

internal sealed class GetInputProductCategoriesQueryHandler(IInputProductQueries queries)
    : IRequestHandler<GetInputProductCategoriesQuery, Result<IReadOnlyList<string>>>
{
    public async Task<Result<IReadOnlyList<string>>> Handle(
        GetInputProductCategoriesQuery request, CancellationToken cancellationToken)
    {
        return Result.Success(await queries.GetCategoriesAsync(cancellationToken));
    }
}

using HQSCare.Application.Features.InputProducts.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.InputProducts.Queries.GetInputProductById;

internal sealed class GetInputProductByIdQueryHandler(IInputProductQueries queries)
    : IRequestHandler<GetInputProductByIdQuery, Result<InputProductDto>>
{
    public async Task<Result<InputProductDto>> Handle(
        GetInputProductByIdQuery request, CancellationToken cancellationToken)
    {
        var product = await queries.GetByIdAsync(request.Id, cancellationToken);
        return product is null
            ? Result.Failure<InputProductDto>(InputProductErrors.NotFound(request.Id))
            : Result.Success(product);
    }
}

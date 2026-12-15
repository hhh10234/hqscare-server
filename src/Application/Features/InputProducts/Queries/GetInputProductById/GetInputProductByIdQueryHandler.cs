using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.InputProducts.Queries.GetInputProductById;

internal sealed class GetInputProductByIdQueryHandler(IInputProductQueries queries)
    : IRequestHandler<GetInputProductByIdQuery, Result<InputProductResponse>>
{
    public async Task<Result<InputProductResponse>> Handle(
        GetInputProductByIdQuery request, CancellationToken cancellationToken)
    {
        var inputProduct = await queries.GetByIdAsync(request.Id, cancellationToken);
        return inputProduct is null
            ? Result.Failure<InputProductResponse>(InputProductErrors.NotFound(request.Id))
            : Result.Success(inputProduct);
    }
}

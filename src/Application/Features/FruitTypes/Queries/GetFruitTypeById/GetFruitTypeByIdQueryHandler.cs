using HQSCare.Application.Features.FruitTypes.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypeById;

internal sealed class GetFruitTypeByIdQueryHandler(IFruitTypeQueries queries)
    : IRequestHandler<GetFruitTypeByIdQuery, Result<FruitTypeDto>>
{
    public async Task<Result<FruitTypeDto>> Handle(
        GetFruitTypeByIdQuery request, CancellationToken cancellationToken)
    {
        var fruitType = await queries.GetByIdAsync(request.Id, cancellationToken);
        return fruitType is null
            ? Result.Failure<FruitTypeDto>(FruitTypeErrors.NotFound(request.Id))
            : Result.Success(fruitType);
    }
}

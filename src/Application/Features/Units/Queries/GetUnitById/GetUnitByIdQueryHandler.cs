using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Units.Queries.GetUnitById;

internal sealed class GetUnitByIdQueryHandler(IUnitQueries queries)
    : IRequestHandler<GetUnitByIdQuery, Result<UnitResponse>>
{
    public async Task<Result<UnitResponse>> Handle(
        GetUnitByIdQuery request, CancellationToken cancellationToken)
    {
        var unit = await queries.GetByIdAsync(request.Id, cancellationToken);
        return unit is null
            ? Result.Failure<UnitResponse>(UnitErrors.NotFound(request.Id))
            : Result.Success(unit);
    }
}

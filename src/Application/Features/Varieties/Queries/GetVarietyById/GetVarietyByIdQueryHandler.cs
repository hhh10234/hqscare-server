using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.Varieties.Queries.GetVarietyById;

internal sealed class GetVarietyByIdQueryHandler(IVarietyQueries queries)
    : IRequestHandler<GetVarietyByIdQuery, Result<VarietyResponse>>
{
    public async Task<Result<VarietyResponse>> Handle(
        GetVarietyByIdQuery request, CancellationToken cancellationToken)
    {
        var variety = await queries.GetByIdAsync(request.Id, cancellationToken);
        return variety is null
            ? Result.Failure<VarietyResponse>(VarietyErrors.NotFound(request.Id))
            : Result.Success(variety);
    }
}

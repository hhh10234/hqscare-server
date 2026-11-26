using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContract;

internal sealed class GetOutputContractQueryHandler(IOutputContractQueries queries)
    : IRequestHandler<GetOutputContractQuery, Result<OutputContractDetailDto>>
{
    public async Task<Result<OutputContractDetailDto>> Handle(GetOutputContractQuery request, CancellationToken ct)
    {
        var detail = await queries.GetDetailAsync(request.Id, ct);
        return detail is null ? Result.Failure<OutputContractDetailDto>(OutputContractErrors.NotFound(request.Id)) : Result.Success(detail);
    }
}

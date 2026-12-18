using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContract;

internal sealed class GetOutputContractQueryHandler(IOutputContractQueries queries)
    : IRequestHandler<GetOutputContractQuery, Result<OutputContractDetailResponse>>
{
    public async Task<Result<OutputContractDetailResponse>> Handle(GetOutputContractQuery request, CancellationToken ct)
    {
        var detail = await queries.GetDetailAsync(request.Id, ct);
        return detail is null ? Result.Failure<OutputContractDetailResponse>(OutputContractErrors.NotFound(request.Id)) : Result.Success(detail);
    }
}

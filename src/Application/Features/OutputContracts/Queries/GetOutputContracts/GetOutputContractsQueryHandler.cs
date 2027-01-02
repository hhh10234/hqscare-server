using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContracts;

internal sealed class GetOutputContractsQueryHandler(IOutputContractQueries queries)
    : IRequestHandler<GetOutputContractsQuery, Result<PaginatedList<OutputContractSummaryResponse>>>
{
    public async Task<Result<PaginatedList<OutputContractSummaryResponse>>> Handle(GetOutputContractsQuery request, CancellationToken ct) =>
        Result.Success(await queries.GetPagedAsync(request, ct));
}

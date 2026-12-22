using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetContractAmendments;

internal sealed class GetContractAmendmentsQueryHandler(IOutputContractQueries queries)
    : IRequestHandler<GetContractAmendmentsQuery, Result<PaginatedList<ContractAmendmentResponse>>>
{
    public async Task<Result<PaginatedList<ContractAmendmentResponse>>> Handle(GetContractAmendmentsQuery request, CancellationToken ct)
    {
        if (!await queries.ContractExistsAsync(request.Id, ct))
        {
            return Result.Failure<PaginatedList<ContractAmendmentResponse>>(OutputContractErrors.NotFound(request.Id));
        }

        return Result.Success(await queries.GetAmendmentsPagedAsync(request.Id, request.PageNumber, request.PageSize, ct));
    }
}

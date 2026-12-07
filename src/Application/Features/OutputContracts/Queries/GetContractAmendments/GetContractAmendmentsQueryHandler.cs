using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetContractAmendments;

internal sealed class GetContractAmendmentsQueryHandler(IContractAmendmentQueries queries)
    : IRequestHandler<GetContractAmendmentsQuery, Result<PaginatedList<ContractAmendmentDto>>>
{
    public async Task<Result<PaginatedList<ContractAmendmentDto>>> Handle(GetContractAmendmentsQuery request, CancellationToken ct)
    {
        if (!await queries.ContractExistsAsync(request.Id, ct))
        {
            return Result.Failure<PaginatedList<ContractAmendmentDto>>(OutputContractErrors.NotFound(request.Id));
        }

        return Result.Success(await queries.GetPagedAsync(request.Id, request.PageNumber, request.PageSize, ct));
    }
}

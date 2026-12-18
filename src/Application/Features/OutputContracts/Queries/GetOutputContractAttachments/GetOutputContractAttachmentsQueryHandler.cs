using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachments;

internal sealed class GetOutputContractAttachmentsQueryHandler(IOutputContractQueries queries)
    : IRequestHandler<GetOutputContractAttachmentsQuery, Result<PaginatedList<AttachmentMetadataResponse>>>
{
    public async Task<Result<PaginatedList<AttachmentMetadataResponse>>> Handle(GetOutputContractAttachmentsQuery request, CancellationToken ct)
    {
        if (!await queries.ContractExistsAsync(request.Id, ct))
        {
            return Result.Failure<PaginatedList<AttachmentMetadataResponse>>(OutputContractErrors.NotFound(request.Id));
        }

        return Result.Success(await queries.GetAttachmentsPagedAsync(request.Id, request.PageNumber, request.PageSize, ct));
    }
}

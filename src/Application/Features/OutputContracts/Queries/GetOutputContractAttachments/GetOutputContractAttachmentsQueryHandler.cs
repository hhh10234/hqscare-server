using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachments;

internal sealed class GetOutputContractAttachmentsQueryHandler(IOutputContractAttachmentQueries queries)
    : IRequestHandler<GetOutputContractAttachmentsQuery, Result<PaginatedList<AttachmentMetadataDto>>>
{
    public async Task<Result<PaginatedList<AttachmentMetadataDto>>> Handle(GetOutputContractAttachmentsQuery request, CancellationToken ct)
    {
        if (!await queries.ContractExistsAsync(request.Id, ct))
        {
            return Result.Failure<PaginatedList<AttachmentMetadataDto>>(OutputContractErrors.NotFound(request.Id));
        }

        return Result.Success(await queries.GetPagedAsync(request.Id, request.PageNumber, request.PageSize, ct));
    }
}

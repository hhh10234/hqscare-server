using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachmentContent;

internal sealed class GetOutputContractAttachmentContentQueryHandler(IOutputContractAttachmentQueries queries, IContractFileStorage storage)
    : IRequestHandler<GetOutputContractAttachmentContentQuery, Result<AttachmentContent>>
{
    public async Task<Result<AttachmentContent>> Handle(GetOutputContractAttachmentContentQuery request, CancellationToken ct)
    {
        var file = await queries.FindFileAsync(request.Id, request.AttachmentId, ct);
        if (file is null)
        {
            return Result.Failure<AttachmentContent>(AttachmentErrors.NotFound);
        }

        var read = await storage.OpenReadAsync(file.ObjectKey, ct);
        return read is null
            ? Result.Failure<AttachmentContent>(AttachmentErrors.ContentNotFound)
            : Result.Success(new AttachmentContent(read.Content, read.Length, file.FileName));
    }
}

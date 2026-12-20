using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.UploadCoordinationDocument;

internal sealed class UploadCoordinationDocumentCommandHandler(ICoordinationDocuments documents)
    : IRequestHandler<UploadCoordinationDocumentCommand, Result<CoordinationDocumentResponse>>
{
    public async Task<Result<CoordinationDocumentResponse>> Handle(UploadCoordinationDocumentCommand request, CancellationToken ct) =>
        await documents.UploadAsync(request.TargetType, request.TargetId, request.FileName!, request.Content!, ct);
}

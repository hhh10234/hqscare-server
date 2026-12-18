using HQSCare.Application.Features.InputCoordination;
using HQSCare.Application.Features.InputCoordination.Commands.UploadCoordinationDocument;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Common.Behaviours;

internal sealed class CoordinationDocumentUploadBehaviour<TRequest, TResponse>(ICoordinationDocuments documents)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull where TResponse : Result
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        if (request is not UploadCoordinationDocumentCommand)
        {
            return await next();
        }
        var committed = false;
        try
        {
            var response = await next();
            committed = response.IsSuccess;
            return response;
        }
        finally
        {
            documents.CompleteUpload(committed);
        }
    }
}

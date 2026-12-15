using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputCoordination.Commands.UploadCoordinationDocument;

public sealed record UploadCoordinationDocumentCommand(string TargetType, Guid TargetId, string? FileName, byte[]? Content)
    : ICommand<Result<CoordinationDocumentResponse>>;

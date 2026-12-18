using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Findings.Commands.UploadFindingPhoto;

public sealed record UploadFindingPhotoCommand(
    Guid OrchardId,
    Guid FindingId,
    IPhotoUploadStreamSource FileSource,
    string? IdempotencyKey = null) : ICommand<Result<UploadFindingPhotoResult>>;

public sealed record UploadFindingPhotoResult(
    FindingPhotoAttachmentResponse Attachment,
    bool IsIdempotentReplay);

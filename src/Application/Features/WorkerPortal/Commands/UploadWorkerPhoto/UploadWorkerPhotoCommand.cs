using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.UploadWorkerPhoto;

public sealed record UploadWorkerPhotoCommand(
    Guid TaskId,
    IPhotoUploadStreamSource FileSource,
    string? IdempotencyKey = null) : ICommand<Result<UploadWorkerPhotoResult>>;

public sealed record UploadWorkerPhotoResult(
    WorkerAttachmentResponse Attachment,
    bool IsIdempotentReplay);

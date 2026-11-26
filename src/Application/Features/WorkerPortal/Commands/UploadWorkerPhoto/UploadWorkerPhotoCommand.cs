using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.UploadWorkerPhoto;

public sealed record UploadWorkerPhotoCommand(
    Guid TaskId,
    IPhotoUploadStreamSource FileSource,
    string? IdempotencyKey = null) : ICommand<Result<UploadWorkerPhotoResult>>;

public sealed record UploadWorkerPhotoResult(
    WorkerAttachmentDto Attachment,
    bool IsIdempotentReplay);

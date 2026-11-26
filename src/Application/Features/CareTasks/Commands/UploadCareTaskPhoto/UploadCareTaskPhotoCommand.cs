using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CareTasks.Commands.UploadCareTaskPhoto;

public sealed record UploadCareTaskPhotoCommand(
    Guid TaskId,
    IPhotoUploadStreamSource FileSource,
    string? IdempotencyKey = null) : ICommand<Result<UploadCareTaskPhotoResult>>;

public sealed record UploadCareTaskPhotoResult(
    AttachmentDto Attachment,
    bool IsIdempotentReplay);

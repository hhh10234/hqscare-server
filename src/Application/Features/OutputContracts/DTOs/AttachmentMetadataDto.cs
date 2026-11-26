namespace HQSCare.Application.Features.OutputContracts.DTOs;

public sealed record AttachmentMetadataDto(Guid Id, string DocumentKind, string FileName, string ContentType, long FileSize,
    DateTimeOffset UploadedAt, bool IsPrimary);

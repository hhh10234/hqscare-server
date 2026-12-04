namespace HQSCare.Application.Features.InputCoordination.DTOs;

public sealed record CoordinationDocumentDto(Guid Id, string TargetType, Guid TargetId, string FileName, string ContentType, long FileSize);

public sealed record CoordinationDocumentDownloadDto(Stream Content, string FileName, string ContentType);

namespace HQSCare.Application.Features.InputCoordination.DTOs;

public sealed record CampaignExportDto(Stream Content, string FileName, string ContentType);

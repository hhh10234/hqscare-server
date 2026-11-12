namespace HQSCare.Application.Features.MemberOrchards.DTOs;

public sealed record MemberOrchardDto(
    Guid Id,
    string OrchardCode,
    string OrchardName,
    string Address,
    decimal? ApproximateArea,
    string? ContactInformation,
    string Status,
    Guid? OwnerId,
    byte[]? RowVersion = null);

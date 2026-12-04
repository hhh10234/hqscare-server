using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.MemberOrchards.DTOs;

public sealed record MemberOrchardDetailDto(
    Guid Id,
    string OrchardName,
    string Address,
    decimal? ApproximateArea,
    string? ContactInformation,
    OrchardStatus Status,
    byte[] RowVersion);

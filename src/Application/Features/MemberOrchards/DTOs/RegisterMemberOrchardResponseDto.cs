using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.MemberOrchards.DTOs;

public sealed record RegisterMemberOrchardResponseDto(
    Guid Id,
    string OrchardCode,
    string OrchardName,
    string Address,
    decimal? ApproximateArea,
    string? ContactInformation,
    OrchardStatus Status);

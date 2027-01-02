using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.MemberOrchards.Contracts;

public sealed record OwnedOrchardResponse(
    Guid Id,
    string OrchardName,
    string Address,
    OrchardStatus Status,
    bool HasBoundary);

public sealed record MemberOrchardDetailResponse(
    Guid Id,
    string OrchardName,
    string Address,
    decimal? ApproximateArea,
    string? ContactInformation,
    OrchardStatus Status,
    byte[] RowVersion);

public sealed record MemberOrchardResponse(
    Guid Id,
    string OrchardName,
    string Address,
    decimal? ApproximateArea,
    string? ContactInformation,
    string Status,
    Guid? OwnerId,
    byte[]? RowVersion = null);

public sealed record RegisterMemberOrchardResponse(
    Guid Id,
    string OrchardName,
    string Address,
    decimal? ApproximateArea,
    string? ContactInformation,
    OrchardStatus Status);

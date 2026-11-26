namespace HQSCare.Application.Features.Users.DTOs;

public sealed record OrchardOwnerDto(
    Guid Id,
    string Username,
    string Email,
    string FullName,
    string PhoneNumber,
    string Role,
    bool IsActive,
    DateTimeOffset CreatedAt,
    string RowVersion,
    Guid? OrchardId,
    string? OrchardName,
    string? OrchardAddress,
    string EffectiveStatus,
    bool EmailVerified);

namespace HQSCare.Application.Features.Users.Contracts;

public sealed record CreateOrchardOwnerResponse(
    Guid Id,
    string Username,
    string Email,
    string FullName,
    string? PhoneNumber,
    string Role,
    Guid? OrchardId);

public sealed record OrchardOwnerResponse(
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
    bool EmailVerified,
    int OrchardCount = 0);

public sealed record UserResponse(
    Guid Id,
    string Username,
    string Email,
    string FullName,
    string? PhoneNumber,
    string Role,
    bool IsActive,
    DateTimeOffset CreatedAt);

public sealed record UserProfileResponse(
    Guid Id,
    string Username,
    string Email,
    string FullName,
    string? PhoneNumber,
    string Role,
    byte[] RowVersion,
    bool MustChangePassword = false,
    Guid? OrchardId = null,
    string? OrchardName = null,
    string? OrchardAddress = null,
    bool EmailVerified = false,
    int OrchardCount = 0);

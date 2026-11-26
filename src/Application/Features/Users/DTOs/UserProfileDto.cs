namespace HQSCare.Application.Features.Users.DTOs;

public sealed record UserProfileDto(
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
    bool EmailVerified = false);

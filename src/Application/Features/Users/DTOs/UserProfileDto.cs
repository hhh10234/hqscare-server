namespace HQSCare.Application.Features.Users.DTOs;

public sealed record UserProfileDto(
    Guid Id,
    string Email,
    string FullName,
    string? PhoneNumber,
    string Role);

namespace HQSCare.Application.Features.Users.DTOs;

public sealed record UserDto(
    Guid Id,
    string Email,
    string FullName,
    string? PhoneNumber,
    string Role,
    bool IsActive,
    DateTimeOffset CreatedAt);

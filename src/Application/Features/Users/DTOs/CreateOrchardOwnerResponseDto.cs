namespace HQSCare.Application.Features.Users.DTOs;

public sealed record CreateOrchardOwnerResponseDto(
    Guid Id,
    string Username,
    string Email,
    string FullName,
    string? PhoneNumber,
    string Role,
    Guid? OrchardId);

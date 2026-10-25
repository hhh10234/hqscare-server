using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Users.Commands.CreateOrchardOwner;

public sealed record CreateOrchardOwnerCommand(
    string Username,
    string Email,
    string FullName,
    string? PhoneNumber,
    string InitialPassword,
    Guid OrchardId) : ICommand<Result<CreateOrchardOwnerResponseDto>>;

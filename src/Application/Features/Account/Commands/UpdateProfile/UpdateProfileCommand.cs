using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Account.Commands.UpdateProfile;

public sealed record UpdateProfileCommand(
    string FullName,
    string? PhoneNumber,
    byte[]? RowVersion = null) : ICommand;

using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Account.Commands.ChangePassword;

public sealed record ChangePasswordCommand(
    string CurrentPassword,
    string NewPassword) : ICommand;

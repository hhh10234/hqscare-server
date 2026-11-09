using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Users.Commands.UnlockOrchardOwner;

public sealed record UnlockOrchardOwnerCommand(
    Guid TargetUserId,
    string Reason) : ICommand;

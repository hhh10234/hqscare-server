using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Users.Commands.ResetOrchardOwnerAccess;

public sealed record ResetOrchardOwnerAccessCommand(
    Guid TargetUserId,
    bool? IdentityVerified,
    string Reason,
    byte[] RowVersion) : ICommand;

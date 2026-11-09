using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Users.Commands.ToggleOrchardOwnerStatus;

public sealed record ToggleOrchardOwnerStatusCommand(
    Guid TargetUserId,
    bool? IsActive,
    string? Reason,
    byte[] RowVersion) : ICommand;

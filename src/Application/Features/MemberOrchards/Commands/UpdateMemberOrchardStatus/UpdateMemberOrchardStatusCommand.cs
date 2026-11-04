using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardStatus;

public sealed record UpdateMemberOrchardStatusCommand(
    Guid Id, bool? IsActive, byte[] RowVersion, string? Reason = null) : ICommand;

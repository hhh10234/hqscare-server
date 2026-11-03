using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.MemberOrchards.Commands.UpdateMemberOrchardInformation;

public sealed record UpdateMemberOrchardInformationCommand(
    Guid Id,
    string OrchardName,
    string Address,
    decimal? ApproximateArea,
    string? ContactInformation,
    byte[] RowVersion,
    bool BoundaryModificationRequested = false) : ICommand;

using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;

public sealed record RegisterMemberOrchardCommand(
    string OrchardName,
    string Address,
    decimal? ApproximateArea,
    string? ContactInformation,
    Guid TargetOwnerId)
    : ICommand<Result<RegisterMemberOrchardResponse>>;

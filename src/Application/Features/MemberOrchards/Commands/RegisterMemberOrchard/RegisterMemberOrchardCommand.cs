using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.MemberOrchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;

public sealed record RegisterMemberOrchardCommand(
    string? OrchardCode,
    string OrchardName,
    string Address,
    decimal? ApproximateArea,
    string? ContactInformation,
    Guid TargetOwnerId)
    : ICommand<Result<RegisterMemberOrchardResponseDto>>;

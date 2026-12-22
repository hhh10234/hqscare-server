using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.AcknowledgeProtocolAdoption;

public sealed record AcknowledgeProtocolAdoptionCommand(
    Guid VarietyLifecycleId,
    Guid? MemberOrchardId = null) : ICommand<Result<ProtocolAdoptionResponse>>;

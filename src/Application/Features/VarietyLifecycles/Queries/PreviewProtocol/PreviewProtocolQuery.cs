using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.PreviewProtocol;

public sealed record PreviewProtocolQuery(ProtocolImpactRequest Request) : IRequest<Result<ProtocolImpactResponse>>
{
    internal CreateVarietyLifecycleCommand? CreateCommand => (Request.Create is { } request)
        ? (request with { PublishImmediately = true }).ToCommand()
        : null;

    internal UpdateVarietyLifecycleCommand? UpdateCommand => (Request.Update is { } request)
        ? (request with { PublishImmediately = true }).ToCommand(Request.TargetLifecycleId.GetValueOrDefault())
        : null;
}

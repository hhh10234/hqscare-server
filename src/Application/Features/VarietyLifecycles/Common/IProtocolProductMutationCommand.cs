using HQSCare.Application.Features.VarietyLifecycles.Contracts;

namespace HQSCare.Application.Features.VarietyLifecycles.Common;

public interface IProtocolProductMutationCommand
{
    List<CreateLifecycleStageInput>? Stages { get; }
}

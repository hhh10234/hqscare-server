using HQSCare.Application.Features.VarietyLifecycles.DTOs;

namespace HQSCare.Application.Features.VarietyLifecycles.Common;

public interface IProtocolProductMutationCommand
{
    List<CreateLifecycleStageInput>? Stages { get; }
}

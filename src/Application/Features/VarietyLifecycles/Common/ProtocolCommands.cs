using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;

namespace HQSCare.Application.Features.VarietyLifecycles.Common;

public static class ProtocolCommands
{
    public static CreateVarietyLifecycleCommand ToCommand(this CreateVarietyLifecycleRequest request)
        => new(request.VarietyId, request.EffectiveDate, request.Stages, request.ProtocolCode, request.ProtocolName,
            request.StandardCode, request.StandardVersion, request.TechnicalReference, request.ScopeType,
            request.DesignatedOrchardIds, request.PublishImmediately, request.ApproverTechnicalTitle,
            request.ApproverCredentialRef, request.ChangeSummary, request.EffectiveTo, request.ReviewOn,
            request.ExcludedOrchardIds, request.ImpactToken, request.ExpectedOrchardScopesEnabled);

    public static UpdateVarietyLifecycleCommand ToCommand(this UpdateVarietyLifecycleRequest request, Guid id)
        => new(id, request.EffectiveDate, request.RowVersion, request.Reason, request.Stages, request.ProtocolName,
            request.StandardCode, request.StandardVersion, request.TechnicalReference, request.ScopeType,
            request.DesignatedOrchardIds, request.PublishImmediately, request.ApproverTechnicalTitle,
            request.ApproverCredentialRef, request.ChangeSummary, request.EffectiveTo, request.ReviewOn,
            request.ExcludedOrchardIds, request.ImpactToken, request.ExpectedOrchardScopesEnabled);
}

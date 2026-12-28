using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.Contracts;

public sealed record ProtocolImpactRequest(
    Guid? TargetLifecycleId,
    CreateVarietyLifecycleRequest? Create,
    UpdateVarietyLifecycleRequest? Update);

public sealed record ProtocolImpactResponse(
    bool OrchardScopesEnabled,
    string? ImpactToken,
    IReadOnlyList<ProtocolOrchardImpactResponse> Orchards,
    IReadOnlyList<Guid> ConflictingOrchardIds);

public sealed record ProtocolOrchardImpactResponse(
    Guid MemberOrchardId,
    string OrchardName,
    Guid? PreviousLifecycleId,
    Guid? ProposedLifecycleId,
    int? PreviousVersion,
    int? ProposedVersion,
    string Decision,
    bool HasActivePlant,
    int ActiveSeasonCount,
    int UnappliedSeasonCount);

public sealed record ProtocolOrchardScopeResponse(
    Guid MemberOrchardId,
    string OrchardName,
    DateOnly ValidFrom,
    DateOnly? ValidTo,
    ProtocolOrchardScopeState State,
    string? Reason);

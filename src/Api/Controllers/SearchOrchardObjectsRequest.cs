using HQSCare.Application.Features.OrchardMap;
using HQSCare.Domain.Enums;

namespace HQSCare.Api.Controllers;

// Arrays (not IReadOnlyList) so that repeated query keys (?lifecycleStatuses=Dead&lifecycleStatuses=Removed) bind reliably.
public sealed record SearchOrchardObjectsRequest(
    string? SearchTerm,
    Guid? ZoneId,
    Guid? RowId,
    Guid? VarietyId,
    PlantLifecycleStatus[]? LifecycleStatuses,
    OrchardObjectType[]? ObjectTypes,
    bool? IsEmptyPosition = null,
    string? FruitType = null,
    Guid? FruitTypeId = null);


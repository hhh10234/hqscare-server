using HQSCare.Application.Features.OrchardMap.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OrchardMap.Contracts;

// An array (not IReadOnlyList) so that repeated query keys (?layers=Zones&layers=Rows) bind reliably.
public sealed record GetOrchardMapRequest(
    OrchardMapLayer[]? Layers,
    double? MinLongitude,
    double? MinLatitude,
    double? MaxLongitude,
    double? MaxLatitude,
    Guid? OrchardId = null);

// Arrays (not IReadOnlyList) so that repeated query keys (?lifecycleStatuses=Dead&lifecycleStatuses=Removed) bind reliably.
public sealed record SearchOrchardObjectsRequest(
    string? SearchTerm,
    Guid? ZoneId,
    Guid? RowId,
    Guid? VarietyId,
    PlantLifecycleStatus[]? LifecycleStatuses,
    OrchardObjectType[]? ObjectTypes,
    bool? IsEmptyPosition = null,
    Guid? FruitTypeId = null,
    Guid? OrchardId = null);

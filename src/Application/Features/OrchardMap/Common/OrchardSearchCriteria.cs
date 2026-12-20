using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OrchardMap.Common;

// Criteria already normalized by the handler: trimmed search term or null, distinct statuses (empty = any), non-empty object types, optional occupancy filter, and optional fruit type ID.
public sealed record OrchardSearchCriteria(
    string? SearchTerm,
    Guid? ZoneId,
    Guid? RowId,
    Guid? VarietyId,
    IReadOnlyCollection<PlantLifecycleStatus> LifecycleStatuses,
    IReadOnlyCollection<OrchardObjectType> ObjectTypes,
    bool? IsEmptyPosition = null,
    Guid? FruitTypeId = null);

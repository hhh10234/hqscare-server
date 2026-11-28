using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OrchardMap;

// Criteria already normalized by the handler: trimmed search term or null, distinct statuses (empty = any), non-empty object types, optional occupancy filter, and normalized fruit type code or null.
public sealed record OrchardSearchCriteria(
    string? SearchTerm,
    Guid? ZoneId,
    Guid? RowId,
    Guid? VarietyId,
    IReadOnlyCollection<PlantLifecycleStatus> LifecycleStatuses,
    IReadOnlyCollection<OrchardObjectType> ObjectTypes,
    bool? IsEmptyPosition = null,
    string? FruitType = null,
    Guid? FruitTypeId = null);


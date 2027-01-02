using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Application.Features.OrchardMap.Common;

namespace HQSCare.Application.Features.OrchardMap.Queries.SearchOrchardObjects;

public sealed record SearchOrchardObjectsQuery(
    string? SearchTerm,
    Guid? ZoneId,
    Guid? RowId,
    Guid? VarietyId,
    IReadOnlyList<PlantLifecycleStatus>? LifecycleStatuses,
    IReadOnlyList<OrchardObjectType>? ObjectTypes,
    bool? IsEmptyPosition = null,
    Guid? FruitTypeId = null,
    bool HasObsoleteFruitTypeQuery = false,
    Guid? OrchardId = null) : IQuery<Result<MapSearchResultResponse>>;

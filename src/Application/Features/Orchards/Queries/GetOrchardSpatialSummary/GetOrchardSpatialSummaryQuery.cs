using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardSpatialSummary;

public sealed record GetOrchardSpatialSummaryQuery(
    Guid OrchardId,
    Guid? ZoneId,
    Guid? VarietyId,
    bool IncludeRowBreakdown,
    Guid? FruitTypeId = null,
    bool HasObsoleteFruitTypeQuery = false) : IQuery<Result<OrchardSpatialSummaryResponse>>;

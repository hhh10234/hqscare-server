using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardSpatialSummary;

public sealed record GetOrchardSpatialSummaryQuery(
    Guid OrchardId,
    Guid? ZoneId,
    Guid? VarietyId,
    string? FruitType,
    bool IncludeRowBreakdown,
    Guid? FruitTypeId = null) : IQuery<Result<OrchardSpatialSummaryDto>>;

using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OrchardMap.Queries.GetOrchardMap;

public sealed record GetOrchardMapQuery(
    IReadOnlyList<OrchardMapLayer>? Layers,
    double? MinLongitude,
    double? MinLatitude,
    double? MaxLongitude,
    double? MaxLatitude) : IQuery<Result<OrchardMapDto>>;


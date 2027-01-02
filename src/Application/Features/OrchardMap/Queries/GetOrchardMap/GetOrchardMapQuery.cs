using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Application.Features.OrchardMap.Common;

namespace HQSCare.Application.Features.OrchardMap.Queries.GetOrchardMap;

public sealed record GetOrchardMapQuery(
    IReadOnlyList<OrchardMapLayer>? Layers,
    double? MinLongitude,
    double? MinLatitude,
    double? MaxLongitude,
    double? MaxLatitude,
    Guid? OrchardId = null) : IQuery<Result<OrchardMapResponse>>;

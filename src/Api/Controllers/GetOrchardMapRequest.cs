using HQSCare.Application.Features.OrchardMap;

namespace HQSCare.Api.Controllers;

// An array (not IReadOnlyList) so that repeated query keys (?layers=Zones&layers=Rows) bind reliably.
public sealed record GetOrchardMapRequest(
    OrchardMapLayer[]? Layers,
    double? MinLongitude,
    double? MinLatitude,
    double? MaxLongitude,
    double? MaxLatitude);

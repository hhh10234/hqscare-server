namespace HQSCare.Application.Features.OrchardMap.Common;

public sealed record MapBoundingBox(
    double MinLongitude,
    double MinLatitude,
    double MaxLongitude,
    double MaxLatitude);

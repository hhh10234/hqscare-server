namespace HQSCare.Application.Features.OrchardMap;

public sealed record MapBoundingBox(
    double MinLongitude,
    double MinLatitude,
    double MaxLongitude,
    double MaxLatitude);


namespace HQSCare.Application.Features.Orchards.Common;

public static class ZoneMapReadPolicy
{
    public const int MaxZonesPerOrchardMapRead = 250;
    public const int MaxTotalPolygonPointsPerOrchardMapRead = 20_000;
    public const int MaxUtf8ResponseBytes = 1_572_864;
}

namespace HQSCare.Domain.Entities;

internal static class CareTaskTargetValidation
{
    internal static bool IsZone(Zone? zone, Guid? zoneId, Guid orchardId) =>
        zone is not null && zone.Id == zoneId && zone.MemberOrchardId == orchardId;

    internal static bool IsRow(PlantingRow? row, Guid? rowId, Guid orchardId, Zone? suppliedZone = null) =>
        row is not null && row.Id == rowId &&
        IsZone(row.Zone ?? suppliedZone, row.ZoneId, orchardId) &&
        (suppliedZone is null || IsZone(suppliedZone, row.ZoneId, orchardId));

    internal static bool IsPlant(Plant? plant, Guid? plantId, Guid orchardId) =>
        plant is not null && plant.Id == plantId &&
        plant.PlantPosition is { } position && position.Id == plant.PlantPositionId &&
        IsRow(position.PlantingRow, position.PlantingRowId, orchardId);
}

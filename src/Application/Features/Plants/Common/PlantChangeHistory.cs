using System.Globalization;
using System.Text.Json;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.Common;

// Shared by every plant use case that ends or creates a plant, so ChangeHistory rows keep one action name and JSON shape
// per kind of change (ADR-021).
internal static class PlantChangeHistory
{
    public const string StatusChangeAction = "StatusChange";

    // CK_ChangeHistories_Action allows only Create/Update/Delete/StatusChange; a replacement plant is a new record, and its
    // link to the old plant is kept in NewValues (replacesPlantId).
    public const string CreateAction = "Create";

    private const string _statusChangedFields = "LifecycleStatus,StatusEffectiveDate,StatusReason";
    private const string _replacementChangedFields = "ReplacesPlantId,VarietyId,PlantingDate";
    private const string _initialRegistrationChangedFields = "PlantPositionId,VarietyId,PlantingDate,LifecycleStatus,StatusEffectiveDate,StatusReason,Notes";

    public static string SerializeStatus(PlantLifecycleStatus status, DateOnly effectiveDate) =>
        JsonSerializer.Serialize(new
        {
            lifecycleStatus = status.ToString(),
            statusEffectiveDate = FormatDate(effectiveDate),
        });

    public static ChangeHistory InitialRegistration(Plant plant, Guid changedBy, DateTimeOffset changedAt) =>
        ChangeHistory.Create(
            entityType: nameof(Plant),
            entityId: plant.Id,
            action: CreateAction,
            changedFields: _initialRegistrationChangedFields,
            oldValues: null,
            newValues: JsonSerializer.Serialize(new
            {
                plantPositionId = plant.PlantPositionId,
                varietyId = plant.VarietyId,
                plantingDate = FormatDate(plant.PlantingDate),
                lifecycleStatus = plant.LifecycleStatus.ToString(),
                statusEffectiveDate = FormatDate(plant.StatusEffectiveDate),
                statusReason = plant.StatusReason,
                notes = plant.Notes,
            }),
            reason: plant.StatusReason,
            changedBy: changedBy,
            actorType: ActorType.User,
            changedAt: changedAt);

    public static ChangeHistory StatusChange(Plant plant, string oldValues, Guid changedBy, DateTimeOffset changedAt) =>
        ChangeHistory.Create(
            entityType: nameof(Plant),
            entityId: plant.Id,
            action: StatusChangeAction,
            changedFields: _statusChangedFields,
            oldValues: oldValues,
            newValues: SerializeStatus(plant.LifecycleStatus, plant.StatusEffectiveDate),
            reason: plant.StatusReason,
            changedBy: changedBy,
            actorType: ActorType.User,
            changedAt: changedAt);

    public static ChangeHistory Replacement(Plant newPlant, string? reason, Guid changedBy, DateTimeOffset changedAt) =>
        ChangeHistory.Create(
            entityType: nameof(Plant),
            entityId: newPlant.Id,
            action: CreateAction,
            changedFields: _replacementChangedFields,
            oldValues: null,
            newValues: JsonSerializer.Serialize(new
            {
                replacesPlantId = newPlant.ReplacesPlantId,
                varietyId = newPlant.VarietyId,
                plantingDate = FormatDate(newPlant.PlantingDate),
            }),
            reason: reason,
            changedBy: changedBy,
            actorType: ActorType.User,
            changedAt: changedAt);

    public static ChangeHistory InformationUpdate(
        Plant plant,
        Guid oldVarietyId,
        DateOnly oldPlantingDate,
        string? oldNotes,
        DateOnly oldEffectiveDate,
        Guid changedBy,
        DateTimeOffset changedAt,
        string clientIp)
    {
        var oldValues = new Dictionary<string, object?>();
        var newValues = new Dictionary<string, object?>();
        var fields = new List<string>();
        if (oldVarietyId != plant.VarietyId)
        {
            fields.Add(nameof(Plant.VarietyId));
            oldValues.Add("varietyId", oldVarietyId);
            newValues.Add("varietyId", plant.VarietyId);
        }

        if (oldPlantingDate != plant.PlantingDate)
        {
            fields.Add(nameof(Plant.PlantingDate));
            oldValues.Add("plantingDate", FormatDate(oldPlantingDate));
            newValues.Add("plantingDate", FormatDate(plant.PlantingDate));
        }

        if (!string.Equals(oldNotes, plant.Notes, StringComparison.Ordinal))
        {
            fields.Add(nameof(Plant.Notes));
            oldValues.Add("notes", oldNotes);
            newValues.Add("notes", plant.Notes);
        }

        if (oldEffectiveDate != plant.StatusEffectiveDate)
        {
            fields.Add(nameof(Plant.StatusEffectiveDate));
            oldValues.Add("statusEffectiveDate", FormatDate(oldEffectiveDate));
            newValues.Add("statusEffectiveDate", FormatDate(plant.StatusEffectiveDate));
        }

        return ChangeHistory.Create(nameof(Plant), plant.Id, "Update", string.Join(',', fields),
            JsonSerializer.Serialize(oldValues), JsonSerializer.Serialize(newValues), null,
            changedBy, ActorType.User, changedAt, clientIp);
    }

    private static string FormatDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

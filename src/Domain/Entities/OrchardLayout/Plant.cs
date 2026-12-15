using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class Plant : BaseEntity
{
    private Plant()
    {
    }

    private Plant(
        Guid id,
        Guid plantPositionId,
        Guid varietyId,
        DateOnly plantingDate,
        PlantLifecycleStatus lifecycleStatus,
        DateOnly statusEffectiveDate,
        string? statusReason,
        string? notes,
        Guid? replacesPlantId)
        : base(id)
    {
        PlantPositionId = plantPositionId;
        VarietyId = varietyId;
        PlantingDate = plantingDate;
        LifecycleStatus = lifecycleStatus;
        StatusEffectiveDate = statusEffectiveDate;
        StatusReason = string.IsNullOrWhiteSpace(statusReason) ? null : statusReason.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        ReplacesPlantId = replacesPlantId;
    }

    public const int MaxStatusReasonLength = 500;
    public const int MaxNotesLength = 500;

    public Guid PlantPositionId { get; private set; }

    public Guid VarietyId { get; private set; }

    public DateOnly PlantingDate { get; private set; }

    public PlantLifecycleStatus LifecycleStatus { get; private set; } = PlantLifecycleStatus.Active;

    public DateOnly StatusEffectiveDate { get; private set; }

    public string? StatusReason { get; private set; }

    public string? Notes { get; private set; }

    public Guid? ReplacesPlantId { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public PlantPosition? PlantPosition { get; private set; }

    public Variety? Variety { get; private set; }

    public Plant? ReplacesPlant { get; private set; }

    public bool IsTerminal => LifecycleStatus is PlantLifecycleStatus.Dead
        or PlantLifecycleStatus.Removed
        or PlantLifecycleStatus.Ended;

    public static Result<Plant> Create(
        Guid plantPositionId,
        Guid varietyId,
        DateOnly plantingDate,
        DateOnly today,
        string? notes = null)
    {
        if (plantPositionId == Guid.Empty)
        {
            throw new ArgumentException("Plant position identifier cannot be empty Guid.", nameof(plantPositionId));
        }

        if (varietyId == Guid.Empty)
        {
            throw new ArgumentException("Variety identifier cannot be empty Guid.", nameof(varietyId));
        }

        if (plantingDate > today)
        {
            return Result.Failure<Plant>(PlantErrors.PlantingDateInFuture);
        }

        if (notes != null && notes.Trim().Length > MaxNotesLength)
        {
            throw new ArgumentException($"Notes cannot exceed {MaxNotesLength} characters.", nameof(notes));
        }

        var plant = new Plant(
            Guid.NewGuid(),
            plantPositionId,
            varietyId,
            plantingDate,
            PlantLifecycleStatus.Active,
            plantingDate,
            null,
            notes,
            null);

        return Result.Success(plant);
    }

    public static Result<Plant> CreateHistorical(
        Guid plantPositionId,
        Guid varietyId,
        DateOnly plantingDate,
        PlantLifecycleStatus initialStatus,
        DateOnly statusEffectiveDate,
        DateOnly today,
        string? statusReason = null,
        string? notes = null)
    {
        if (plantPositionId == Guid.Empty)
        {
            throw new ArgumentException("Plant position identifier cannot be empty Guid.", nameof(plantPositionId));
        }

        if (varietyId == Guid.Empty)
        {
            throw new ArgumentException("Variety identifier cannot be empty Guid.", nameof(varietyId));
        }

        if (!Enum.IsDefined(initialStatus))
        {
            return Result.Failure<Plant>(PlantErrors.InvalidLifecycleStatus);
        }

        if (plantingDate > today)
        {
            return Result.Failure<Plant>(PlantErrors.PlantingDateInFuture);
        }

        if (plantingDate > statusEffectiveDate)
        {
            return Result.Failure<Plant>(PlantErrors.StatusEffectiveDateBeforePlantingDate);
        }

        if (statusEffectiveDate > today)
        {
            return Result.Failure<Plant>(PlantErrors.StatusEffectiveDateInFuture);
        }

        if (initialStatus != PlantLifecycleStatus.Active && string.IsNullOrWhiteSpace(statusReason))
        {
            return Result.Failure<Plant>(PlantErrors.StatusReasonRequired);
        }

        if (statusReason != null && statusReason.Trim().Length > MaxStatusReasonLength)
        {
            throw new ArgumentException($"Status reason cannot exceed {MaxStatusReasonLength} characters.", nameof(statusReason));
        }

        if (notes != null && notes.Trim().Length > MaxNotesLength)
        {
            throw new ArgumentException($"Notes cannot exceed {MaxNotesLength} characters.", nameof(notes));
        }

        var plant = new Plant(
            Guid.NewGuid(),
            plantPositionId,
            varietyId,
            plantingDate,
            initialStatus,
            statusEffectiveDate,
            statusReason,
            notes,
            null);

        return Result.Success(plant);
    }

    public Result UpdateInformation(
        Guid varietyId,
        DateOnly plantingDate,
        string? notes,
        DateOnly today,
        DateOnly? predecessorEffectiveDate = null)
    {
        if (LifecycleStatus != PlantLifecycleStatus.Active)
        {
            return Result.Failure(PlantErrors.CannotChangeTerminalPlant);
        }

        if (varietyId == Guid.Empty)
        {
            throw new ArgumentException("Variety identifier cannot be empty Guid.", nameof(varietyId));
        }

        var normalizedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (normalizedNotes?.Length > MaxNotesLength)
        {
            throw new ArgumentException($"Notes cannot exceed {MaxNotesLength} characters.", nameof(notes));
        }

        if (plantingDate > today)
        {
            return Result.Failure(PlantErrors.PlantingDateInFuture);
        }

        if (ReplacesPlantId.HasValue && !predecessorEffectiveDate.HasValue)
        {
            throw new InvalidOperationException("A replacement plant requires its predecessor's effective date.");
        }

        if (predecessorEffectiveDate.HasValue && plantingDate < predecessorEffectiveDate.Value)
        {
            return Result.Failure(PlantErrors.ReplacementPlantingDateBeforeOldPlantEffectiveDate);
        }

        var effectiveDate = StatusEffectiveDate == PlantingDate ? plantingDate : StatusEffectiveDate;
        if (plantingDate > effectiveDate)
        {
            return Result.Failure(PlantErrors.StatusEffectiveDateBeforePlantingDate);
        }

        VarietyId = varietyId;
        PlantingDate = plantingDate;
        Notes = normalizedNotes;
        StatusEffectiveDate = effectiveDate;
        return Result.Success();
    }

    public Result EndPlant(
        PlantLifecycleStatus terminalStatus,
        DateOnly effectiveDate,
        string reason,
        DateOnly today)
    {
        if (IsTerminal)
        {
            return Result.Failure(PlantErrors.CannotChangeTerminalPlant);
        }

        if (LifecycleStatus != PlantLifecycleStatus.Active)
        {
            return Result.Failure(PlantErrors.CannotEndNonActivePlant);
        }

        if (terminalStatus is not (PlantLifecycleStatus.Dead
            or PlantLifecycleStatus.Removed
            or PlantLifecycleStatus.Ended))
        {
            return Result.Failure(PlantErrors.InvalidTerminalStatus);
        }

        if (effectiveDate < PlantingDate)
        {
            return Result.Failure(PlantErrors.StatusEffectiveDateBeforePlantingDate);
        }

        if (effectiveDate > today)
        {
            return Result.Failure(PlantErrors.StatusEffectiveDateInFuture);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(PlantErrors.StatusReasonRequired);
        }

        if (reason.Trim().Length > MaxStatusReasonLength)
        {
            throw new ArgumentException($"Status reason cannot exceed {MaxStatusReasonLength} characters.", nameof(reason));
        }

        LifecycleStatus = terminalStatus;
        StatusEffectiveDate = effectiveDate;
        StatusReason = reason.Trim();

        return Result.Success();
    }

    public static Result<(Plant? endedOldPlant, Plant newPlant)> ReplacePlant(
        Plant oldPlant,
        Guid varietyId,
        DateOnly newPlantingDate,
        DateOnly today,
        PlantLifecycleStatus oldPlantTerminalStatus = PlantLifecycleStatus.Removed,
        string? oldPlantStatusReason = null,
        string? newPlantNotes = null)
    {
        ArgumentNullException.ThrowIfNull(oldPlant);

        if (varietyId == Guid.Empty)
        {
            throw new ArgumentException("Variety identifier cannot be empty Guid.", nameof(varietyId));
        }

        if (newPlantNotes != null && newPlantNotes.Trim().Length > MaxNotesLength)
        {
            throw new ArgumentException($"Notes cannot exceed {MaxNotesLength} characters.", nameof(newPlantNotes));
        }

        if (oldPlantStatusReason != null && oldPlantStatusReason.Trim().Length > MaxStatusReasonLength)
        {
            throw new ArgumentException($"Status reason cannot exceed {MaxStatusReasonLength} characters.", nameof(oldPlantStatusReason));
        }

        if (newPlantingDate > today)
        {
            return Result.Failure<(Plant? endedOldPlant, Plant newPlant)>(PlantErrors.PlantingDateInFuture);
        }

        if (oldPlant.LifecycleStatus == PlantLifecycleStatus.Active)
        {
            if (oldPlantTerminalStatus is not (PlantLifecycleStatus.Removed or PlantLifecycleStatus.Ended))
            {
                return Result.Failure<(Plant? endedOldPlant, Plant newPlant)>(PlantErrors.InvalidReplacementTerminalStatus);
            }

            var trimmedReason = oldPlantStatusReason?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedReason))
            {
                return Result.Failure<(Plant? endedOldPlant, Plant newPlant)>(PlantErrors.StatusReasonRequired);
            }

            if (newPlantingDate < oldPlant.PlantingDate)
            {
                return Result.Failure<(Plant? endedOldPlant, Plant newPlant)>(PlantErrors.StatusEffectiveDateBeforePlantingDate);
            }

            // F3: All validations for new plant and old plant terminal transition succeeded.
            // Instantiate new plant before mutating old plant.
            var newPlant = new Plant(
                Guid.NewGuid(),
                oldPlant.PlantPositionId,
                varietyId,
                newPlantingDate,
                PlantLifecycleStatus.Active,
                newPlantingDate,
                null,
                newPlantNotes,
                oldPlant.Id);

            // Mutate old plant atomically upon confirmed replacement validity
            oldPlant.LifecycleStatus = oldPlantTerminalStatus;
            oldPlant.StatusEffectiveDate = newPlantingDate;
            oldPlant.StatusReason = trimmedReason;

            return Result.Success<(Plant? endedOldPlant, Plant newPlant)>((oldPlant, newPlant));
        }

        if (oldPlant.IsTerminal)
        {
            if (newPlantingDate < oldPlant.StatusEffectiveDate)
            {
                return Result.Failure<(Plant? endedOldPlant, Plant newPlant)>(PlantErrors.ReplacementPlantingDateBeforeOldPlantEffectiveDate);
            }

            var newPlant = new Plant(
                Guid.NewGuid(),
                oldPlant.PlantPositionId,
                varietyId,
                newPlantingDate,
                PlantLifecycleStatus.Active,
                newPlantingDate,
                null,
                newPlantNotes,
                oldPlant.Id);

            return Result.Success<(Plant? endedOldPlant, Plant newPlant)>((null, newPlant));
        }

        return Result.Failure<(Plant? endedOldPlant, Plant newPlant)>(PlantErrors.CannotEndNonActivePlant);
    }
}

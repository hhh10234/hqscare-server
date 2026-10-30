namespace HQSCare.Api.Controllers;

public sealed record ReplacePlantRequest(
    Guid? CurrentPlantId,
    Guid VarietyId,
    DateOnly? PlantingDate,
    string? Reason,
    IReadOnlyList<Guid>? ConfirmedOpenTaskIds = null);

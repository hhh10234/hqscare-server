namespace HQSCare.Api.Controllers;

public sealed record ReplacePlantRequest(
    Guid? CurrentPlantId,
    Guid VarietyId,
    DateOnly? PlantingDate,
    string? Reason = null,
    string? ConfirmedOpenTasksVersion = null,
    string? RowVersion = null);

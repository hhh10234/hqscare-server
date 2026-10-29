namespace HQSCare.Api.Controllers;

public sealed record ReplacePlantRequest(
    Guid VarietyId,
    DateOnly? PlantingDate,
    string? Reason,
    bool ConfirmOpenTasks = false);

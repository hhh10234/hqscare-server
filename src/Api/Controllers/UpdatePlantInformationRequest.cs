namespace HQSCare.Api.Controllers;

public sealed record UpdatePlantInformationRequest(Guid? VarietyId, DateOnly? PlantingDate, string? Notes, string? RowVersion);

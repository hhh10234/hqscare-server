namespace HQSCare.Api.Controllers;

public sealed record RecordTaskLaborCostRequest(
    decimal? TotalLaborCost,
    string? LaborCostNote,
    string? CorrectionReason,
    byte[] RowVersion);

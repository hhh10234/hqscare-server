namespace HQSCare.Application.Features.Plants.DTOs;

// Counts are totals in the database; each list holds only the newest items (SPEC section 14).
public sealed record PlantLinkedHistoryDto(
    IReadOnlyList<PlantTaskHistoryItemDto> CareTasks,
    int CareTaskCount,
    IReadOnlyList<PlantTaskHistoryItemDto> CorrectiveTasks,
    int CorrectiveTaskCount,
    IReadOnlyList<PlantInspectionHistoryItemDto> Inspections,
    int InspectionCount,
    IReadOnlyList<PlantFindingHistoryItemDto> Findings,
    int FindingCount,
    bool HarvestHistoryAvailable);


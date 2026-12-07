using HQSCare.Application.Features.HarvestRecords.DTOs;

namespace HQSCare.Application.Features.HarvestRecords;

public sealed record PhiAssessmentTarget(
    Guid CropSeasonId,
    Guid ZoneId,
    Guid? HarvestRecordId,
    Guid? DeliveryLotId,
    DateOnly? HarvestDate);

public sealed record PhiScheduleApplicationContext(string ApplicationUse, string ApplicationMethod, string DoseUnit);

public interface IPhiComplianceQueries
{
    Task<PhiAssessmentDto> AssessAsync(
        Guid cropSeasonId, Guid zoneId, Guid? harvestRecordId, Guid? deliveryLotId, DateOnly? harvestDate, CancellationToken ct);

    /// <summary>Returns one assessment per distinct target. Callers must authorize all targets before calling.</summary>
    Task<IReadOnlyDictionary<PhiAssessmentTarget, PhiAssessmentDto>> AssessBatchAsync(
        IReadOnlyCollection<PhiAssessmentTarget> targets, CancellationToken ct);

    Task<DateOnly?> GetVerifiedEarliestHarvestDateAsync(Guid cropSeasonId, Guid zoneId, CancellationToken ct);

    Task<IReadOnlyList<PhiVerifiedLabelBasisDto>> GetVerifiedLabelBasisAsync(
        Guid cropSeasonId, Guid zoneId, Guid inputProductId, DateOnly useDate, CancellationToken ct);

    Task<IReadOnlyList<PhiScheduleApplicationContext>> GetVerifiedScheduleApplicationContextsAsync(
        Guid cropSeasonId, Guid zoneId, Guid varietyId, Guid careActionId, Guid inputProductId, decimal plannedQuantity,
        CancellationToken ct);
}

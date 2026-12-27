using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.UnitTests.Features.HarvestRecords;

public sealed class FakeHarvestRecordRepository : IHarvestRecordRepository
{
    public List<HarvestRecord> Records { get; } = [];
    public List<HarvestRecord> Added { get; } = [];
    public byte[]? LastOriginalRowVersion { get; private set; }
    public int TrackCorrectionCallCount { get; private set; }
    public HarvestRecord? TrackedRecord { get; private set; }
    public IReadOnlyCollection<Guid>? TrackedAddedGradeIds { get; private set; }

    public Task<HarvestRecord?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Records.FirstOrDefault(r => r.Id == id));
    }

    public Task<HarvestRecord?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Records.FirstOrDefault(r => r.Id == id));
    }

    public Task<HarvestRecord?> GetForCorrectionAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        LastOriginalRowVersion = originalRowVersion;
        return Task.FromResult(Records.FirstOrDefault(r => r.Id == id));
    }

    public void TrackCorrection(HarvestRecord record, IReadOnlyCollection<Guid> addedGradeIds)
    {
        TrackCorrectionCallCount++;
        TrackedRecord = record;
        TrackedAddedGradeIds = addedGradeIds;
    }

    public Task<bool> HasRecordsForSeasonAsync(Guid cropSeasonId, CancellationToken ct = default)
    {
        return Task.FromResult(Records.Any(r => r.CropSeasonId == cropSeasonId));
    }

    public Task AddAsync(HarvestRecord record, CancellationToken ct = default)
    {
        Records.Add(record);
        Added.Add(record);
        return Task.CompletedTask;
    }

    public static void SetRowVersion(HarvestRecord record, byte[] rowVersion) =>
        typeof(HarvestRecord).GetProperty(nameof(HarvestRecord.RowVersion))!.SetValue(record, rowVersion);
}

internal sealed class FakeHarvestUsageQueries : IHarvestUsageQueries
{
    public decimal UsedKg { get; set; }

    public Task<decimal> GetUsedKgAsync(Guid harvestRecordId, Guid? excludingLotId, CancellationToken ct) => Task.FromResult(UsedKg);

    public Task<IReadOnlyDictionary<Guid, decimal>> GetUsedKgAsync(IReadOnlyCollection<Guid> harvestRecordIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(harvestRecordIds.ToDictionary(id => id, _ => UsedKg));
}

internal sealed class FakePhiComplianceQueries : IPhiComplianceQueries
{
    public Task<PhiAssessmentResponse> AssessAsync(
        Guid cropSeasonId, Guid zoneId, Guid? harvestRecordId, Guid? deliveryLotId, DateOnly? harvestDate, CancellationToken ct) =>
        Task.FromResult(new PhiAssessmentResponse(PhiAssessmentStatus.InsufficientEvidence, [PhiReasonCode.IncompleteApplicationHistory],
            harvestDate, null, [], false, false));

    public Task<IReadOnlyDictionary<PhiAssessmentTarget, PhiAssessmentResponse>> AssessBatchAsync(
        IReadOnlyCollection<PhiAssessmentTarget> targets, CancellationToken ct) => throw new NotSupportedException();

    public Task<DateOnly?> GetVerifiedEarliestHarvestDateAsync(Guid cropSeasonId, Guid zoneId, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<PhiVerifiedLabelBasisResponse>> GetVerifiedLabelBasisAsync(
        Guid cropSeasonId, Guid zoneId, Guid inputProductId, DateOnly useDate, CancellationToken ct) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<PhiScheduleApplicationContext>> GetVerifiedScheduleApplicationContextsAsync(
        Guid cropSeasonId, Guid zoneId, Guid varietyId, Guid careActionId, Guid inputProductId, decimal plannedQuantity,
        CancellationToken ct) => throw new NotSupportedException();
}

using HQSCare.Domain.Entities;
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

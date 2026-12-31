using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class HarvestRecordRepository(ApplicationDbContext context)
    : IHarvestRecordRepository
{
    public async Task<HarvestRecord?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.HarvestRecords
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<HarvestRecord?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.HarvestRecords
            .Include(x => x.CropSeason)
            .Include(x => x.Zone)
            .Include(x => x.MeasurementUnit)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<HarvestRecord?> GetForCorrectionAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var record = await context.HarvestRecords
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (record is not null)
        {
            context.Entry(record).Property(x => x.RowVersion).OriginalValue = originalRowVersion;
        }

        return record;
    }

    public void TrackCorrection(HarvestRecord record)
    {
        // A correction may repeat the current values; forcing a root UPDATE makes SQL Server check the row version.
        context.Entry(record).Property(x => x.CorrectionReason).IsModified = true;
        context.PendingHarvestCorrections.Add(record);
    }

    public async Task<bool> HasRecordsForSeasonAsync(Guid cropSeasonId, CancellationToken ct = default)
    {
        return await context.HarvestRecords
            .AnyAsync(x => x.CropSeasonId == cropSeasonId, ct);
    }

    public async Task AddAsync(HarvestRecord record, CancellationToken ct = default)
    {
        await context.HarvestRecords.AddAsync(record, ct);
    }
}

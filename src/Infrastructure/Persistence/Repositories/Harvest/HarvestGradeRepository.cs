using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class HarvestGradeRepository(ApplicationDbContext context)
    : IHarvestGradeRepository
{
    public async Task<HarvestGrade?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.HarvestGrades
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<HarvestGrade?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.HarvestGrades
            .Include(x => x.MemberOrchard)
            .Include(x => x.Variety)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<HarvestGrade?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        var grade = await context.HarvestGrades.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (grade is not null)
        {
            context.Entry(grade).Property(x => x.RowVersion).OriginalValue = originalRowVersion;
        }

        return grade;
    }

    public async Task<IReadOnlyList<HarvestGrade>> GetByIdsAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return await context.HarvestGrades
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(ct);
    }

    public async Task<int> CountByOrchardAndVarietyAsync(
        Guid memberOrchardId,
        Guid varietyId,
        CancellationToken ct = default)
    {
        return await context.HarvestGrades
            .CountAsync(x => x.MemberOrchardId == memberOrchardId && x.VarietyId == varietyId, ct);
    }

    public async Task<IReadOnlyList<HarvestGrade>> GetByOrchardAndVarietyAsync(
        Guid memberOrchardId,
        Guid varietyId,
        CancellationToken ct = default)
    {
        return await context.HarvestGrades
            .Where(x => x.MemberOrchardId == memberOrchardId && x.VarietyId == varietyId)
            .OrderBy(x => x.GradeOrder)
            .ToListAsync(ct);
    }

    public async Task<bool> ExistsByNameAsync(
        Guid memberOrchardId,
        Guid varietyId,
        string gradeName,
        Guid? excludeId = null,
        CancellationToken ct = default)
    {
        var query = context.HarvestGrades
            .Where(x => x.MemberOrchardId == memberOrchardId &&
                        x.VarietyId == varietyId &&
                        x.GradeName == gradeName);

        if (excludeId.HasValue)
        {
            query = query.Where(x => x.Id != excludeId.Value);
        }

        return await query.AnyAsync(ct);
    }

    public async Task<bool> IsUsedAsync(Guid gradeId, CancellationToken ct = default)
    {
        var inRecords = await context.HarvestGradeQuantities
            .AnyAsync(x => x.HarvestGradeId == gradeId, ct);

        if (inRecords)
        {
            return true;
        }

        var inRevenue = await context.RevenueTransactions
            .AnyAsync(x => x.HarvestGradeId == gradeId, ct);

        if (inRevenue)
        {
            return true;
        }

        return await context.SeasonProductionSummaryGrades
            .AnyAsync(x => x.HarvestGradeId == gradeId, ct);
    }

    public async Task AddAsync(HarvestGrade grade, CancellationToken ct = default)
    {
        await context.HarvestGrades.AddAsync(grade, ct);
    }

    public void Remove(HarvestGrade grade)
    {
        context.HarvestGrades.Remove(grade);
    }
}

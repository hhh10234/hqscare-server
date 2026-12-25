using HQSCare.Application.Features.HarvestGrades;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class HarvestGradeQueries(ApplicationDbContext context) : IHarvestGradeQueries
{
    // IsUsed uses the same three references as IHarvestGradeRepository.IsUsedAsync, so the list shows Delete only when delete can succeed.
    private IQueryable<HarvestGradeResponse> ProjectToResponse(IQueryable<HarvestGrade> grades) => grades.Select(x => new HarvestGradeResponse(
        x.Id,
        x.VarietyId,
        x.GradeName,
        x.GradeOrder,
        x.Description,
        x.Status,
        context.HarvestGradeQuantities.Any(q => q.HarvestGradeId == x.Id)
            || context.RevenueTransactions.Any(r => r.HarvestGradeId == x.Id)
            || context.SeasonProductionSummaryGrades.Any(s => s.HarvestGradeId == x.Id),
        x.RowVersion));

    public async Task<IReadOnlyList<HarvestGradeResponse>> GetListAsync(
        Guid orchardId,
        Guid varietyId,
        HarvestGradeStatus? status,
        CancellationToken ct = default)
    {
        var query = context.HarvestGrades
            .AsNoTracking()
            .Where(x => x.MemberOrchardId == orchardId && x.VarietyId == varietyId);

        if (status.HasValue)
        {
            query = query.Where(x => x.Status == status.Value);
        }

        var items = await ProjectToResponse(query
            .OrderBy(x => x.GradeOrder)
            .ThenBy(x => x.GradeName)
            .ThenBy(x => x.Id)
            .Take(HarvestGrade.MaxGradesPerVariety))
            .ToListAsync(ct);

        return items;
    }

    public async Task<HarvestGradeResponse?> GetByIdAsync(
        Guid orchardId,
        Guid varietyId,
        Guid gradeId,
        CancellationToken ct = default)
    {
        var query = context.HarvestGrades
            .AsNoTracking()
            .Where(x => x.Id == gradeId && x.MemberOrchardId == orchardId && x.VarietyId == varietyId);

        return await ProjectToResponse(query).FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<string>> GetNameSuggestionsAsync(Guid varietyId, CancellationToken ct = default)
    {
        var rows = await context.HarvestGrades.AsNoTracking()
            .Where(x => x.VarietyId == varietyId && x.Status == HarvestGradeStatus.Active)
            .Select(x => new { x.GradeName, x.GradeOrder })
            .ToListAsync(ct);
        return rows.GroupBy(x => x.GradeName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new { Name = g.First().GradeName.Trim(), Order = g.Min(x => x.GradeOrder) })
            .OrderBy(x => x.Order).ThenBy(x => x.Name, StringComparer.Ordinal)
            .Select(x => x.Name).ToArray();
    }
}

using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class HarvestRecordQueries(ApplicationDbContext context, IPhiComplianceQueries phiComplianceQueries,
    IHarvestUsageQueries harvestUsage) : IHarvestRecordQueries
{
    private static readonly Expression<Func<HarvestRecord, HarvestRecordResponse>> ToResponse = r => new HarvestRecordResponse(
        r.Id,
        r.CropSeasonId,
        r.ZoneId,
        r.HarvestDate,
        r.MeasurementUnitId,
        r.MeasurementUnit!.Code,
        r.MeasurementUnit!.Name,
        r.EnteredQuantity,
        r.TotalHarvestedQuantity,
        r.EstimatedDiscardedQuantity,
        r.GradeQuantities.Sum(g => (decimal?)g.Quantity) ?? 0m,
        r.CorrectionReason,
        r.CorrectionReason != null,
        r.RowVersion,
        r.GradeQuantities
            .OrderBy(g => g.HarvestGrade!.GradeOrder)
            .ThenBy(g => g.HarvestGrade!.GradeName)
            .ThenBy(g => g.HarvestGradeId)
            .Select(g => new HarvestRecordGradeQuantityResponse(
                g.HarvestGradeId,
                g.HarvestGrade!.GradeName,
                g.HarvestGrade!.GradeOrder,
                g.HarvestGrade!.Status,
                g.Quantity))
            .ToList());

    public async Task<PaginatedList<HarvestRecordResponse>> GetListAsync(
        Guid cropSeasonId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.HarvestRecords
            .AsNoTracking()
            .Where(r => r.CropSeasonId == cropSeasonId);

        var count = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(r => r.HarvestDate)
            .ThenBy(r => r.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(ToResponse)
            .ToListAsync(ct);

        var targets = items.Select(r => new PhiAssessmentTarget(r.CropSeasonId, r.ZoneId, r.Id, null, r.HarvestDate)).ToArray();
        var assessments = await phiComplianceQueries.AssessBatchAsync(targets, ct);
        var used = await harvestUsage.GetUsedKgAsync(items.Select(r => r.Id).ToArray(), ct);
        var assessed = items.Select((record, index) => record with
        {
            PhiAssessment = assessments[targets[index]], DeliveredQuantityKg = used.GetValueOrDefault(record.Id)
        }).ToList();
        return new PaginatedList<HarvestRecordResponse>(assessed, count, pageNumber, pageSize);
    }

    public async Task<HarvestRecordResponse?> GetByIdAsync(
        Guid cropSeasonId,
        Guid harvestRecordId,
        CancellationToken ct = default)
    {
        var record = await context.HarvestRecords
            .AsNoTracking()
            .Where(r => r.Id == harvestRecordId && r.CropSeasonId == cropSeasonId)
            .Select(ToResponse)
            .FirstOrDefaultAsync(ct);
        if (record is null)
        {
            return null;
        }

        var assessment = await phiComplianceQueries.AssessAsync(record.CropSeasonId, record.ZoneId, record.Id, null, record.HarvestDate, ct);
        return record with { PhiAssessment = assessment, DeliveredQuantityKg = await harvestUsage.GetUsedKgAsync(record.Id, null, ct) };
    }
}

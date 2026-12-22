using System.Globalization;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Inspections;
using HQSCare.Application.Features.Inspections.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InspectionQueries(ApplicationDbContext context) : IInspectionQueries
{
    public async Task<PaginatedList<InspectionSummaryResponse>> GetPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        InspectionScope? scope,
        InspectionOutcome? result,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken ct = default)
    {
        var query = context.InspectionResults
            .AsNoTracking()
            .Where(x => x.MemberOrchardId == orchardId);

        if (scope.HasValue)
        {
            query = query.Where(x => x.Scope == scope.Value);
        }

        if (result.HasValue)
        {
            query = query.Where(x => x.Result == result.Value);
        }

        if (fromDate.HasValue)
        {
            query = query.Where(x => x.InspectionDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(x => x.InspectionDate <= toDate.Value);
        }

        var totalCount = await query.CountAsync(ct);
        var offset = (int)(((long)pageNumber - 1) * pageSize);

        var rows = await query
            .OrderByDescending(x => x.InspectionDate)
            .ThenBy(x => x.Id)
            .Skip(offset)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.InspectionDate,
                x.Scope,
                x.TargetZoneId,
                x.TargetRowId,
                x.TargetPlantId,
                TargetZoneName = x.TargetZone != null ? x.TargetZone.ZoneName : null,
                TargetRowName = x.TargetRow != null ? x.TargetRow.RowName : null,
                PlantPositionCode = x.TargetPlant != null && x.TargetPlant.PlantPosition != null
                    ? (int?)x.TargetPlant.PlantPosition.PositionCode
                    : null,
                x.Result,
                HasPlannedCareAction = x.PlannedCareActionId != null,
                x.Notes,
                x.CreatedAt
            })
            .ToListAsync(ct);

        var items = rows.ConvertAll(r => new InspectionSummaryResponse
        {
            Id = r.Id,
            InspectionDate = r.InspectionDate,
            Scope = r.Scope,
            TargetZoneId = r.TargetZoneId,
            TargetRowId = r.TargetRowId,
            TargetPlantId = r.TargetPlantId,
            TargetDisplayName = r.Scope == InspectionScope.Zone
                ? r.TargetZoneName ?? string.Empty
                : r.Scope == InspectionScope.Row
                    ? r.TargetRowName ?? string.Empty
                    : r.PlantPositionCode.HasValue
                        ? "P-" + r.PlantPositionCode.Value.ToString(CultureInfo.InvariantCulture)
                        : string.Empty,
            Result = r.Result,
            HasPlannedCareAction = r.HasPlannedCareAction,
            NotesSnippet = r.Notes is null
                ? null
                : r.Notes.Length > 150
                    ? string.Concat(r.Notes.AsSpan(0, 150), "...")
                    : r.Notes,
            CreatedAt = r.CreatedAt
        });

        return new PaginatedList<InspectionSummaryResponse>(items, totalCount, pageNumber, pageSize);
    }

    public async Task<InspectionDetailResponse?> GetByIdAsync(
        Guid orchardId,
        Guid inspectionId,
        CancellationToken ct = default)
    {
        var row = await context.InspectionResults
            .AsNoTracking()
            .Where(x => x.MemberOrchardId == orchardId && x.Id == inspectionId)
            .Select(x => new
            {
                x.Id,
                x.MemberOrchardId,
                x.InspectionDate,
                x.Scope,
                x.TargetZoneId,
                x.TargetRowId,
                x.TargetPlantId,
                AncestorZoneName = x.Scope == InspectionScope.Zone
                    ? (x.TargetZone != null ? x.TargetZone.ZoneName : null)
                    : x.Scope == InspectionScope.Row
                        ? (x.TargetRow != null && x.TargetRow.Zone != null ? x.TargetRow.Zone.ZoneName : null)
                        : (x.TargetPlant != null && x.TargetPlant.PlantPosition != null && x.TargetPlant.PlantPosition.PlantingRow != null && x.TargetPlant.PlantPosition.PlantingRow.Zone != null
                            ? x.TargetPlant.PlantPosition.PlantingRow.Zone.ZoneName
                            : null),
                AncestorRowName = x.Scope == InspectionScope.Row
                    ? (x.TargetRow != null ? x.TargetRow.RowName : null)
                    : x.Scope == InspectionScope.Plant
                        ? (x.TargetPlant != null && x.TargetPlant.PlantPosition != null && x.TargetPlant.PlantPosition.PlantingRow != null
                            ? x.TargetPlant.PlantPosition.PlantingRow.RowName
                            : null)
                        : null,
                PlantPositionCode = x.Scope == InspectionScope.Plant && x.TargetPlant != null && x.TargetPlant.PlantPosition != null
                    ? (int?)x.TargetPlant.PlantPosition.PositionCode
                    : null,
                x.PlannedCareActionId,
                x.Result,
                x.Notes,
                x.CreatedAt,
                x.RowVersion,
                HasFindings = context.Findings.Any(finding => finding.InspectionResultId == x.Id)
            })
            .FirstOrDefaultAsync(ct);

        if (row is null)
        {
            return null;
        }

        return new InspectionDetailResponse
        {
            Id = row.Id,
            MemberOrchardId = row.MemberOrchardId,
            InspectionDate = row.InspectionDate,
            Scope = row.Scope,
            TargetZoneId = row.TargetZoneId,
            TargetRowId = row.TargetRowId,
            TargetPlantId = row.TargetPlantId,
            AncestorZoneName = row.AncestorZoneName,
            AncestorRowName = row.AncestorRowName,
            TargetPlantCode = row.PlantPositionCode.HasValue
                ? "P-" + row.PlantPositionCode.Value.ToString(CultureInfo.InvariantCulture)
                : null,
            PlannedCareActionId = row.PlannedCareActionId,
            Result = row.Result,
            Notes = row.Notes,
            CreatedAt = row.CreatedAt,
            RowVersion = Convert.ToBase64String(row.RowVersion),
            HasFindings = row.HasFindings,
            RecentCorrections = await context.GetRecentCorrectionsAsync("InspectionResult", row.Id, "InspectionDetails", ct)
        };
    }
}

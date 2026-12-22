using System.Globalization;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Findings;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class FindingQueries(ApplicationDbContext context) : IFindingQueries
{
    public async Task<PaginatedList<FindingSummaryResponse>> GetPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        IReadOnlyList<FindingStatus>? statuses,
        bool? isUnresolved,
        InspectionScope? affectedScope,
        DateOnly? fromDate,
        DateOnly? toDate,
        CancellationToken ct = default)
    {
        var query = context.Findings
            .AsNoTracking()
            .Where(x => x.MemberOrchardId == orchardId);

        if (isUnresolved == true)
        {
            query = query.Where(x => x.Status != FindingStatus.Resolved && x.Status != FindingStatus.Cancelled);
        }

        if (statuses is { Count: > 0 })
        {
            var statusList = statuses.ToList();
            query = query.Where(x => statusList.Contains(x.Status));
        }

        if (affectedScope.HasValue)
        {
            query = query.Where(x => x.AffectedScope == affectedScope.Value);
        }

        if (fromDate.HasValue)
        {
            query = query.Where(x => x.RecordedDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(x => x.RecordedDate <= toDate.Value);
        }

        var totalCount = await query.CountAsync(ct);
        var offset = (int)(((long)pageNumber - 1) * pageSize);

        var rows = await query
            .OrderByDescending(x => x.RecordedDate)
            .ThenBy(x => x.Id)
            .Skip(offset)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.RecordedDate,
                x.Status,
                x.AffectedScope,
                x.AffectedZoneId,
                x.AffectedRowId,
                x.AffectedPlantId,
                TargetZoneName = x.AffectedZone != null ? x.AffectedZone.ZoneName : null,
                TargetRowName = x.AffectedRow != null ? x.AffectedRow.RowName : null,
                PlantPositionCode = x.AffectedPlant != null && x.AffectedPlant.PlantPosition != null
                    ? (int?)x.AffectedPlant.PlantPosition.PositionCode
                    : null,
                x.Description,
                ObservationCount = x.Observations.Count,
                HasLinkedCorrectiveTasks = context.CareTasks.Any(t => t.FindingId == x.Id),
                x.ResolvedDate
            })
            .ToListAsync(ct);

        var items = rows.ConvertAll(r => new FindingSummaryResponse
        {
            Id = r.Id,
            RecordedDate = r.RecordedDate,
            Status = r.Status,
            AffectedScope = r.AffectedScope,
            AffectedZoneId = r.AffectedZoneId,
            AffectedRowId = r.AffectedRowId,
            AffectedPlantId = r.AffectedPlantId,
            TargetDisplayName = r.AffectedScope == InspectionScope.Zone
                ? r.TargetZoneName ?? string.Empty
                : r.AffectedScope == InspectionScope.Row
                    ? r.TargetRowName ?? string.Empty
                    : r.PlantPositionCode.HasValue
                        ? "P-" + r.PlantPositionCode.Value.ToString(CultureInfo.InvariantCulture)
                        : string.Empty,
            DescriptionSnippet = r.Description.Length > 150
                ? string.Concat(r.Description.AsSpan(0, 150), "...")
                : r.Description,
            ObservationCount = r.ObservationCount,
            HasLinkedCorrectiveTasks = r.HasLinkedCorrectiveTasks,
            ResolvedDate = r.ResolvedDate
        });

        return new PaginatedList<FindingSummaryResponse>(items, totalCount, pageNumber, pageSize);
    }

    public async Task<FindingDetailResponse?> GetByIdAsync(
        Guid orchardId,
        Guid findingId,
        CancellationToken ct = default)
    {
        var row = await context.Findings
            .AsNoTracking()
            .Where(x => x.MemberOrchardId == orchardId && x.Id == findingId)
            .Select(x => new
            {
                x.Id,
                x.MemberOrchardId,
                x.InspectionResultId,
                x.AffectedScope,
                x.AffectedZoneId,
                x.AffectedRowId,
                x.AffectedPlantId,
                AncestorZoneName = x.AffectedScope == InspectionScope.Zone
                    ? (x.AffectedZone != null ? x.AffectedZone.ZoneName : null)
                    : x.AffectedScope == InspectionScope.Row
                        ? (x.AffectedRow != null && x.AffectedRow.Zone != null ? x.AffectedRow.Zone.ZoneName : null)
                        : (x.AffectedPlant != null && x.AffectedPlant.PlantPosition != null && x.AffectedPlant.PlantPosition.PlantingRow != null && x.AffectedPlant.PlantPosition.PlantingRow.Zone != null
                            ? x.AffectedPlant.PlantPosition.PlantingRow.Zone.ZoneName
                            : null),
                AncestorRowName = x.AffectedScope == InspectionScope.Row
                    ? (x.AffectedRow != null ? x.AffectedRow.RowName : null)
                    : x.AffectedScope == InspectionScope.Plant
                        ? (x.AffectedPlant != null && x.AffectedPlant.PlantPosition != null && x.AffectedPlant.PlantPosition.PlantingRow != null
                            ? x.AffectedPlant.PlantPosition.PlantingRow.RowName
                            : null)
                        : null,
                PlantPositionCode = x.AffectedScope == InspectionScope.Plant && x.AffectedPlant != null && x.AffectedPlant.PlantPosition != null
                    ? (int?)x.AffectedPlant.PlantPosition.PositionCode
                    : null,
                x.Description,
                x.Notes,
                x.Status,
                x.RecordedDate,
                x.ResolvedDate,
                x.RowVersion,
                TotalObservationCount = x.Observations.Count,
                TotalCorrectiveTaskCount = context.CareTasks.Count(t => t.FindingId == x.Id)
            })
            .FirstOrDefaultAsync(ct);

        if (row is null)
        {
            return null;
        }

        var observations = await context.FindingObservations
            .AsNoTracking()
            .Where(o => o.FindingId == findingId)
            .OrderByDescending(o => o.ObservationDate)
            .ThenByDescending(o => o.Id)
            .Take(50)
            .Select(o => new ObservationItem
            {
                Id = o.Id,
                ObservationDate = o.ObservationDate,
                Observation = o.Observation
            })
            .ToListAsync(ct);

        var linkedTasks = await context.CareTasks
            .AsNoTracking()
            .Where(t => t.FindingId == findingId)
            .OrderByDescending(t => t.ExecutionDate)
            .ThenBy(t => t.Id)
            .Take(20)
            .Select(t => new LinkedTaskItem
            {
                TaskId = t.Id,
                ChosenTreatment = t.ChosenTreatment ?? string.Empty,
                Status = t.Status,
                ExecutionDate = t.ExecutionDate!.Value
            })
            .ToListAsync(ct);

        var photos = await context.Attachments
            .AsNoTracking()
            .Where(a => a.EntityType == "Finding" &&
                        a.EntityId == findingId &&
                        a.FileType == FileType.Photo &&
                        a.DocumentKind == DocumentKind.FindingPhoto)
            .OrderBy(a => a.UploadedAt)
            .ThenBy(a => a.Id)
            .Take(10)
            .Select(a => new FindingPhotoItemResponse
            {
                Id = a.Id,
                FileName = a.FileName,
                ContentType = a.ContentType,
                FileSize = a.FileSize,
                UploadedAt = a.UploadedAt
            })
            .ToListAsync(ct);

        return new FindingDetailResponse
        {
            Id = row.Id,
            MemberOrchardId = row.MemberOrchardId,
            InspectionResultId = row.InspectionResultId,
            AffectedScope = row.AffectedScope,
            AffectedZoneId = row.AffectedZoneId,
            AffectedRowId = row.AffectedRowId,
            AffectedPlantId = row.AffectedPlantId,
            AncestorZoneName = row.AncestorZoneName,
            AncestorRowName = row.AncestorRowName,
            AffectedPlantCode = row.PlantPositionCode.HasValue
                ? "P-" + row.PlantPositionCode.Value.ToString(CultureInfo.InvariantCulture)
                : null,
            Description = row.Description,
            Notes = row.Notes,
            Status = row.Status,
            RecordedDate = row.RecordedDate,
            ResolvedDate = row.ResolvedDate,
            RowVersion = RowVersionHelper.ToBase64(row.RowVersion),
            TotalObservationCount = row.TotalObservationCount,
            IsObservationListTruncated = row.TotalObservationCount > 50,
            Observations = observations,
            TotalCorrectiveTaskCount = row.TotalCorrectiveTaskCount,
            IsCorrectiveTaskListTruncated = row.TotalCorrectiveTaskCount > 20,
            LinkedCorrectiveTasks = linkedTasks,
            Photos = photos,
            RecentCorrections = await context.GetRecentCorrectionsAsync("Finding", row.Id, "Description,Notes", ct)
        };
    }
}

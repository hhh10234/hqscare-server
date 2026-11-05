using System.Data;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PlantPositionQueries(ApplicationDbContext context) : IPlantPositionQueries
{
    public async Task<Result<RowPreviewSnapshot>> GetRowPreviewSnapshotAsync(
        Guid orchardId,
        Guid zoneId,
        Guid rowId,
        Guid ownerId,
        CancellationToken ct = default)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        // 1. Check Orchard exists and belongs to owner
        var orchard = await context.MemberOrchards
            .AsNoTracking()
            .Where(o => o.Id == orchardId && o.OwnerId == ownerId)
            .Select(o => new { o.Id, o.Status })
            .FirstOrDefaultAsync(ct);

        if (orchard is null)
        {
            await transaction.CommitAsync(ct);
            return Result.Failure<RowPreviewSnapshot>(MemberOrchardErrors.NotFound(orchardId));
        }

        var isOrchardActive = orchard.Status == OrchardStatus.Active;

        // 2. Check Zone exists and scalar vertex count before hydrating geometry
        var zoneMeta = await context.Zones
            .AsNoTracking()
            .Where(z => z.Id == zoneId && z.MemberOrchardId == orchardId)
            .Select(z => new { z.Id, VertexCount = (int?)z.ZonePolygon.NumPoints })
            .FirstOrDefaultAsync(ct);

        if (zoneMeta is null)
        {
            await transaction.CommitAsync(ct);
            return Result.Failure<RowPreviewSnapshot>(ZoneErrors.NotFound(zoneId));
        }

        if (zoneMeta.VertexCount > 500)
        {
            await transaction.CommitAsync(ct);
            return Result.Failure<RowPreviewSnapshot>(PlantPositionErrors.ResourceBudgetExceeded);
        }

        var zone = await context.Zones
            .AsNoTracking()
            .Where(z => z.Id == zoneId)
            .Select(z => new { z.Id, z.ZonePolygon, z.RowVersion })
            .FirstAsync(ct);

        // 3. Check Row exists and scalar vertex count before hydrating geometry
        var rowMeta = await context.PlantingRows
            .AsNoTracking()
            .Where(r => r.Id == rowId && r.ZoneId == zoneId)
            .Select(r => new { r.Id, VertexCount = (int?)r.RowLineGeometry.NumPoints })
            .FirstOrDefaultAsync(ct);

        if (rowMeta is null)
        {
            await transaction.CommitAsync(ct);
            return Result.Failure<RowPreviewSnapshot>(PlantingRowErrors.NotFound(rowId));
        }

        if (rowMeta.VertexCount > 200)
        {
            await transaction.CommitAsync(ct);
            return Result.Failure<RowPreviewSnapshot>(PlantPositionErrors.ResourceBudgetExceeded);
        }

        var row = await context.PlantingRows
            .AsNoTracking()
            .Where(r => r.Id == rowId)
            .Select(r => new { r.Id, r.RowLineGeometry, r.RowVersion })
            .FirstAsync(ct);

        // 4. Scalar check position count before reading positions list
        var positionCount = await context.PlantPositions
            .AsNoTracking()
            .CountAsync(p => p.PlantingRowId == rowId, ct);

        if (positionCount > 2000)
        {
            await transaction.CommitAsync(ct);
            return Result.Failure<RowPreviewSnapshot>(PlantPositionErrors.ResourceBudgetExceeded);
        }

        var positions = await context.PlantPositions
            .AsNoTracking()
            .Where(p => p.PlantingRowId == rowId)
            .OrderBy(p => p.PositionCode)
            .Select(p => new DetachedPlantPosition(
                p.Id,
                p.PositionCode,
                p.Coordinates,
                p.RowVersion,
                p.Plants.Any()))
            .ToListAsync(ct);

        // 5. Check if row has any plants
        var hasPlants = await context.Plants
            .AsNoTracking()
            .AnyAsync(p => context.PlantPositions
                .Where(pos => pos.PlantingRowId == rowId)
                .Select(pos => pos.Id)
                .Contains(p.PlantPositionId), ct);

        // 6. Check ChangeHistory for positions
        var positionIds = positions.Select(p => p.Id).ToList();
        var anyHistory = await context.ChangeHistories
            .AsNoTracking()
            .AnyAsync(ch => ch.EntityType == "PlantPosition" && positionIds.Contains(ch.EntityId), ct);

        // Commit transaction immediately upon detaching DTO snapshot
        await transaction.CommitAsync(ct);

        return Result.Success(new RowPreviewSnapshot(
            orchard.Id,
            isOrchardActive,
            zone.Id,
            zone.ZonePolygon,
            zone.RowVersion,
            row.Id,
            row.RowLineGeometry,
            row.RowVersion,
            positions,
            hasPlants,
            anyHistory));
    }

    public async Task<Result<PlantPositionListResponse>> GetPositionsListAsync(
        Guid orchardId,
        Guid zoneId,
        Guid rowId,
        Guid ownerId,
        CancellationToken ct = default)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var orchard = await context.MemberOrchards
            .AsNoTracking()
            .Where(o => o.Id == orchardId && o.OwnerId == ownerId)
            .Select(o => new { o.Id })
            .FirstOrDefaultAsync(ct);

        if (orchard is null)
        {
            await transaction.CommitAsync(ct);
            return Result.Failure<PlantPositionListResponse>(MemberOrchardErrors.NotFound(orchardId));
        }

        var zone = await context.Zones
            .AsNoTracking()
            .Where(z => z.Id == zoneId && z.MemberOrchardId == orchardId)
            .Select(z => new { z.Id })
            .FirstOrDefaultAsync(ct);

        if (zone is null)
        {
            await transaction.CommitAsync(ct);
            return Result.Failure<PlantPositionListResponse>(ZoneErrors.NotFound(zoneId));
        }

        var row = await context.PlantingRows
            .AsNoTracking()
            .Where(r => r.Id == rowId && r.ZoneId == zoneId)
            .Select(r => new { r.Id })
            .FirstOrDefaultAsync(ct);

        if (row is null)
        {
            await transaction.CommitAsync(ct);
            return Result.Failure<PlantPositionListResponse>(PlantingRowErrors.NotFound(rowId));
        }

        var positionCount = await context.PlantPositions
            .AsNoTracking()
            .CountAsync(p => p.PlantingRowId == rowId, ct);

        if (positionCount > 2000)
        {
            await transaction.CommitAsync(ct);
            return Result.Failure<PlantPositionListResponse>(PlantPositionErrors.ResourceBudgetExceeded);
        }

        var positions = await context.PlantPositions
            .AsNoTracking()
            .Where(p => p.PlantingRowId == rowId)
            .OrderBy(p => p.PositionCode)
            .Select(p => new PlantPositionListItemDto(
                p.Id,
                p.PositionCode,
                new PositionCoordinatesDto(p.Coordinates.X, p.Coordinates.Y),
                p.Plants.Any(),
                Convert.ToBase64String(p.RowVersion)))
            .ToListAsync(ct);

        await transaction.CommitAsync(ct);

        return Result.Success(new PlantPositionListResponse(row.Id, positions.Count, positions));
    }
}

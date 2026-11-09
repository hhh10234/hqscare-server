using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class VarietyLifecycleQueries(ApplicationDbContext context) : IVarietyLifecycleQueries
{
    public async Task<VarietyLifecycleDetailDto?> GetDetailByIdAsync(Guid ownerId, Guid id, CancellationToken ct = default)
    {
        return await context.VarietyLifecycles
            .AsNoTracking()
            .Where(x => x.Id == id && x.MemberOrchard!.OwnerId == ownerId)
            .Select(x => new VarietyLifecycleDetailDto
            {
                Id = x.Id,
                MemberOrchardId = x.MemberOrchardId,
                VarietyId = x.VarietyId,
                VarietyName = x.Variety != null ? x.Variety.Name : string.Empty,
                FruitTypeName = x.Variety != null && x.Variety.FruitType != null ? x.Variety.FruitType.Name : string.Empty,
                Version = x.Version,
                EffectiveDate = x.EffectiveDate,
                IsCurrent = x.IsCurrent,
                RowVersion = Convert.ToBase64String(x.RowVersion),
                Stages = x.Stages.OrderBy(s => s.StageOrder).Select(s => new LifecycleStageDto
                {
                    Id = s.Id,
                    StageOrder = s.StageOrder,
                    StageName = s.StageName,
                    TechnicalGuidance = s.TechnicalGuidance,
                    SeasonalStages = s.SeasonalStages.OrderBy(ss => ss.StageOrder).Select(ss => new SeasonalStageDto
                    {
                        Id = ss.Id,
                        StageOrder = ss.StageOrder,
                        StageName = ss.StageName,
                        CareActions = ss.CareActions.Select(ca => new CareActionDto
                        {
                            Id = ca.Id,
                            CareType = ca.CareType,
                            Recurrence = ca.Recurrence,
                            CycleIntervalDays = ca.CycleIntervalDays,
                            Milestone = ca.Milestone,
                            Instructions = ca.Instructions,
                            DefaultInventoryItemId = ca.DefaultInventoryItemId,
                            DefaultItemName = ca.DefaultInventoryItem != null ? ca.DefaultInventoryItem.ItemName : null,
                            UnitCode = ca.DefaultInventoryItem != null && ca.DefaultInventoryItem.StockUnit != null ? ca.DefaultInventoryItem.StockUnit.Code : null,
                            UnitName = ca.DefaultInventoryItem != null && ca.DefaultInventoryItem.StockUnit != null ? ca.DefaultInventoryItem.StockUnit.Name : null,
                            DefaultQuantity = ca.DefaultQuantity
                        }).ToList()
                    }).ToList()
                }).ToList()
            })
            .FirstOrDefaultAsync(ct);
    }

    public async Task<VarietyLifecycleDetailDto?> GetCurrentByVarietyAsync(Guid ownerId, Guid varietyId, CancellationToken ct = default)
    {
        return await context.VarietyLifecycles
            .AsNoTracking()
            .Where(x => x.VarietyId == varietyId && x.IsCurrent && x.MemberOrchard!.OwnerId == ownerId)
            .Select(x => new VarietyLifecycleDetailDto
            {
                Id = x.Id,
                MemberOrchardId = x.MemberOrchardId,
                VarietyId = x.VarietyId,
                VarietyName = x.Variety != null ? x.Variety.Name : string.Empty,
                FruitTypeName = x.Variety != null && x.Variety.FruitType != null ? x.Variety.FruitType.Name : string.Empty,
                Version = x.Version,
                EffectiveDate = x.EffectiveDate,
                IsCurrent = x.IsCurrent,
                RowVersion = Convert.ToBase64String(x.RowVersion),
                Stages = x.Stages.OrderBy(s => s.StageOrder).Select(s => new LifecycleStageDto
                {
                    Id = s.Id,
                    StageOrder = s.StageOrder,
                    StageName = s.StageName,
                    TechnicalGuidance = s.TechnicalGuidance,
                    SeasonalStages = s.SeasonalStages.OrderBy(ss => ss.StageOrder).Select(ss => new SeasonalStageDto
                    {
                        Id = ss.Id,
                        StageOrder = ss.StageOrder,
                        StageName = ss.StageName,
                        CareActions = ss.CareActions.Select(ca => new CareActionDto
                        {
                            Id = ca.Id,
                            CareType = ca.CareType,
                            Recurrence = ca.Recurrence,
                            CycleIntervalDays = ca.CycleIntervalDays,
                            Milestone = ca.Milestone,
                            Instructions = ca.Instructions,
                            DefaultInventoryItemId = ca.DefaultInventoryItemId,
                            DefaultItemName = ca.DefaultInventoryItem != null ? ca.DefaultInventoryItem.ItemName : null,
                            UnitCode = ca.DefaultInventoryItem != null && ca.DefaultInventoryItem.StockUnit != null ? ca.DefaultInventoryItem.StockUnit.Code : null,
                            UnitName = ca.DefaultInventoryItem != null && ca.DefaultInventoryItem.StockUnit != null ? ca.DefaultInventoryItem.StockUnit.Name : null,
                            DefaultQuantity = ca.DefaultQuantity
                        }).ToList()
                    }).ToList()
                }).ToList()
            })
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PaginatedList<VarietyLifecycleSummaryDto>> GetPagedSummaryAsync(
        Guid ownerId,
        Guid? varietyId,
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

        var query = context.VarietyLifecycles
            .AsNoTracking()
            .Where(x => x.IsCurrent && x.MemberOrchard!.OwnerId == ownerId);

        if (varietyId.HasValue)
        {
            query = query.Where(x => x.VarietyId == varietyId.Value);
        }

        var count = await query.CountAsync(ct);

        var items = await query
            .OrderBy(x => x.Variety != null ? x.Variety.Name : string.Empty)
            .ThenBy(x => x.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(x => new VarietyLifecycleSummaryDto
            {
                Id = x.Id,
                VarietyId = x.VarietyId,
                VarietyName = x.Variety != null ? x.Variety.Name : string.Empty,
                FruitTypeName = x.Variety != null && x.Variety.FruitType != null ? x.Variety.FruitType.Name : string.Empty,
                CurrentVersion = x.Version,
                EffectiveDate = x.EffectiveDate,
                StageCount = x.Stages.Count,
                RowVersion = Convert.ToBase64String(x.RowVersion)
            })
            .ToListAsync(ct);

        return new PaginatedList<VarietyLifecycleSummaryDto>(items, count, pageNumber, pageSize);
    }

    public async Task<IReadOnlyList<VarietyLifecycleVersionDto>?> GetVersionsByLifecycleIdAsync(
        Guid ownerId,
        Guid id,
        CancellationToken ct = default)
    {
        var target = await context.VarietyLifecycles
            .AsNoTracking()
            .Where(x => x.Id == id && x.MemberOrchard!.OwnerId == ownerId)
            .Select(x => new { x.MemberOrchardId, x.VarietyId })
            .FirstOrDefaultAsync(ct);

        if (target is null)
        {
            return null;
        }

        return await context.VarietyLifecycles
            .AsNoTracking()
            .Where(x => x.MemberOrchardId == target.MemberOrchardId && x.VarietyId == target.VarietyId)
            .OrderByDescending(x => x.Version)
            .Select(x => new VarietyLifecycleVersionDto
            {
                Id = x.Id,
                Version = x.Version,
                EffectiveDate = x.EffectiveDate,
                IsCurrent = x.IsCurrent,
                CreatedAt = context.ChangeHistories
                    .Where(h => h.EntityType == "VarietyLifecycle" && h.EntityId == x.Id)
                    .Select(h => h.ChangedAt)
                    .FirstOrDefault()
            })
            .ToListAsync(ct);
    }
}

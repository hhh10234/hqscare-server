using HQSCare.Application.Features.Dashboards;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class RecordDetailQueries(ApplicationDbContext context) : IRecordDetailQueries
{
    public async Task<SafeRecordDetailResponse?> GetRecordDetailAsync(
        string recordType,
        Guid recordId,
        Guid userId,
        bool isCooperativeRepresentative,
        CancellationToken ct = default)
    {
        return recordType switch
        {
            RecordTypeWhitelist.OrchardSupplyRequest => await GetSupplyRequestTargetAsync(recordId, userId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.DeliveryLot => await GetDeliveryLotTargetAsync(recordId, userId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.ContractAllocation => await GetAllocationDetailAsync(recordId, userId, ct),
            RecordTypeWhitelist.CareTask => await GetCareTaskDetailAsync(recordId, userId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.CropSeason => await GetCropSeasonDetailAsync(recordId, userId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.Finding => await GetFindingDetailAsync(recordId, userId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.InventoryItem => await GetInventoryItemDetailAsync(recordId, userId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.ExpectedCare => await GetExpectedCareDetailAsync(recordId, userId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.InputCampaign => await GetInputCampaignDetailAsync(recordId, userId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.OutputContract => await GetOutputContractDetailAsync(recordId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.OutputCommitment => await GetOutputCommitmentDetailAsync(recordId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.SupplementaryRequest => await GetSupplementaryRequestDetailAsync(recordId, userId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.SeasonProductionSummary => await GetSeasonProductionSummaryDetailAsync(recordId, userId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.VarietyLifecycle => await GetProtocolDetailAsync(recordId, userId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.ProtocolException => await GetProtocolExceptionDetailAsync(recordId, userId, isCooperativeRepresentative, ct),
            RecordTypeWhitelist.ProtocolCareObligation => await GetProtocolCareObligationDetailAsync(recordId, userId, isCooperativeRepresentative, ct),
            _ => null
        };
    }

    private async Task<SafeRecordDetailResponse?> GetCareTaskDetailAsync(
        Guid recordId, Guid userId, bool isHtx, CancellationToken ct)
    {
        if (isHtx)
        {
            return null;
        }

        const int detailCollectionLimit = 100;
        var task = await context.CareTasks.AsNoTracking()
            .Where(x => x.Id == recordId && x.MemberOrchard!.OwnerId == userId)
            .Select(x => new
            {
                x.Id,
                x.TaskType,
                x.ExecutionDate,
                x.Status,
                x.TotalLaborCost,
                x.WorkInstructions,
                x.TargetScope,
                x.TargetZoneId,
                x.TargetRowId,
                x.TargetPlantId,
                MaterialsCount = x.Resources.Count,
                TargetPlantsCount = x.TargetPlants.Count,
                TargetPlantIds = x.TargetPlants.OrderBy(p => p.PlantId)
                    .Take(detailCollectionLimit).Select(p => p.PlantId).ToList(),
                Materials = x.Resources.OrderBy(r => r.Id).Take(detailCollectionLimit)
                    .Select(r => new SafeTaskResourceDetailResponse(
                        r.Id, r.InventoryItemId, r.InventoryItem!.ItemName,
                        r.PlannedQuantity, r.ReservedQuantity, r.ActualQuantityUsed,
                        r.ReturnedQuantity, r.DamagedQuantity, r.LostQuantity)).ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (task is null)
        {
            return null;
        }

        var taskName = task.TaskType.ToString();
        return new SafeRecordDetailResponse(
            RecordTypeWhitelist.CareTask,
            task.Id,
            taskName,
            task.Status.ToString(),
            CareTask: new SafeCareTaskDetailResponse(
                task.Id,
                taskName,
                task.ExecutionDate,
                task.Status.ToString(),
                null,
                task.TotalLaborCost,
                task.MaterialsCount,
                task.WorkInstructions,
                task.TargetScope?.ToString(),
                task.TargetZoneId,
                task.TargetRowId,
                task.TargetPlantId,
                task.TargetPlantsCount,
                task.TargetPlantIds,
                task.Materials,
                detailCollectionLimit));
    }

    private async Task<SafeRecordDetailResponse?> GetCropSeasonDetailAsync(
        Guid recordId, Guid userId, bool isHtx, CancellationToken ct)
    {
        if (isHtx)
        {
            return null;
        }

        var season = await context.CropSeasons.AsNoTracking()
            .Include(x => x.Zone!)
                .ThenInclude(z => z.MemberOrchard)
            .FirstOrDefaultAsync(x => x.Id == recordId, ct);

        if (season?.Zone?.MemberOrchard?.OwnerId != userId)
        {
            return null;
        }

        var totalYield = await context.HarvestRecords.AsNoTracking()
            .Where(hr => hr.CropSeasonId == recordId)
            .SumAsync(hr => (decimal?)hr.TotalHarvestedQuantity, ct) ?? 0m;

        var totalRevenue = await context.RevenueTransactions.AsNoTracking()
            .Where(rt => rt.CropSeasonId == recordId)
            .SumAsync(rt => (decimal?)rt.Amount, ct) ?? 0m;

        var verifiedResources = await context.TaskResources.AsNoTracking()
            .Where(tr => tr.CareTask != null
                         && tr.CareTask.CropSeasonId == recordId
                         && tr.CareTask.Status == CareTaskStatus.Verified
                         && tr.ActualQuantityUsed > 0)
            .Select(tr => new { tr.ActualQuantityUsed, tr.CostBasisAtPosting })
            .ToListAsync(ct);

        decimal consumableCost = verifiedResources
            .Where(r => r.CostBasisAtPosting != null)
            .Sum(r => (r.ActualQuantityUsed ?? 0m) * r.CostBasisAtPosting!.Value);
        bool hasUnknownCost = verifiedResources.Any(r => r.CostBasisAtPosting == null);

        var laborTasks = await context.CareTasks.AsNoTracking()
            .Where(ctTask => ctTask.CropSeasonId == recordId
                             && (ctTask.Status == CareTaskStatus.Completed || ctTask.Status == CareTaskStatus.Verified))
            .Select(ctTask => new { ctTask.TotalLaborCost })
            .ToListAsync(ct);

        int unrecordedLaborCount = laborTasks.Count(t => t.TotalLaborCost == null);
        bool hasUnrecordedLabor = unrecordedLaborCount > 0;
        decimal totalRecordedLabor = laborTasks
            .Where(t => t.TotalLaborCost != null)
            .Sum(t => t.TotalLaborCost!.Value);

        var directExpenses = await context.OperationalExpenses.AsNoTracking()
            .Include(oe => oe.RelatedCareTask)
            .Where(oe => oe.RelatedCropSeasonId == recordId || (oe.RelatedCareTask != null && oe.RelatedCareTask.CropSeasonId == recordId))
            .ToListAsync(ct);

        bool inconsistentAttribution = false;
        decimal totalDirectExpenses = 0m;
        foreach (var oe in directExpenses)
        {
            var expSeason = oe.RelatedCropSeasonId;
            var taskSeason = oe.RelatedCareTask?.CropSeasonId;
            if (expSeason != null && taskSeason != null && expSeason != taskSeason)
            {
                inconsistentAttribution = true;
                continue;
            }
            totalDirectExpenses += oe.Amount;
        }

        var costAttributionStatus = inconsistentAttribution
            ? "InconsistentAttribution"
            : (hasUnknownCost ? "UnknownConsumableCost" : "Attributed");

        decimal? estimatedOpCost = (hasUnknownCost || inconsistentAttribution)
            ? null
            : (consumableCost + totalRecordedLabor + totalDirectExpenses);

        decimal? estimatedMargin = estimatedOpCost.HasValue
            ? (totalRevenue - estimatedOpCost.Value)
            : null;

        return new SafeRecordDetailResponse(
            RecordTypeWhitelist.CropSeason,
            season.Id,
            season.SeasonName,
            season.Status.ToString(),
            CropSeason: new SafeCropSeasonDetailResponse(
                season.Id,
                season.SeasonName,
                season.Status.ToString(),
                season.StartDate,
                season.EndDate,
                season.ZoneId,
                season.Zone?.ZoneName,
                totalYield,
                totalRevenue,
                consumableCost,
                hasUnknownCost,
                totalRecordedLabor,
                unrecordedLaborCount,
                hasUnrecordedLabor,
                totalDirectExpenses,
                estimatedOpCost,
                estimatedMargin,
                costAttributionStatus));
    }

    private async Task<SafeRecordDetailResponse?> GetFindingDetailAsync(
        Guid recordId, Guid userId, bool isHtx, CancellationToken ct)
    {
        if (isHtx)
        {
            return null;
        }

        var finding = await context.Findings.AsNoTracking()
            .Include(x => x.MemberOrchard)
            .FirstOrDefaultAsync(x => x.Id == recordId, ct);

        if (finding?.MemberOrchard?.OwnerId != userId)
        {
            return null;
        }

        return new SafeRecordDetailResponse(
            RecordTypeWhitelist.Finding,
            finding.Id,
            finding.Description,
            finding.Status.ToString(),
            Finding: new SafeFindingDetailResponse(
                finding.Id,
                finding.Description,
                finding.Status.ToString(),
                finding.RecordedDate,
                finding.AffectedScope.ToString(),
                finding.Notes));
    }

    private async Task<SafeRecordDetailResponse?> GetInventoryItemDetailAsync(
        Guid recordId, Guid userId, bool isHtx, CancellationToken ct)
    {
        if (isHtx)
        {
            return null;
        }

        var item = await context.InventoryItems.AsNoTracking()
            .Include(x => x.MemberOrchard)
            .Include(x => x.StockUnit)
            .FirstOrDefaultAsync(x => x.Id == recordId, ct);

        if (item?.MemberOrchard?.OwnerId != userId)
        {
            return null;
        }

        return new SafeRecordDetailResponse(
            RecordTypeWhitelist.InventoryItem,
            item.Id,
            item.ItemName,
            item.ItemType.ToString(),
            InventoryItem: new SafeInventoryItemDetailResponse(
                item.Id,
                item.ItemName,
                item.ItemType.ToString(),
                item.OnHandQuantity,
                item.ReservedQuantity,
                // Consumable material availability is on-hand minus reserved; tools keep the AvailableQuantity pool.
                item.ItemType == InventoryItemType.ConsumableMaterial
                    ? item.OnHandQuantity - item.ReservedQuantity
                    : item.AvailableQuantity,
                item.StockUnit?.Name));
    }

    private async Task<SafeRecordDetailResponse?> GetExpectedCareDetailAsync(
        Guid recordId, Guid userId, bool isHtx, CancellationToken ct)
    {
        if (isHtx)
        {
            return null;
        }

        var care = await context.ExpectedCares.AsNoTracking()
            .Where(x => x.Id == recordId && x.CropSeasonStage!.CropSeason!.Zone!.MemberOrchard!.OwnerId == userId)
            .Select(x => new SafeExpectedCareDetailResponse(
                x.Id,
                x.CareAction != null ? x.CareAction.CareType : "Expected Care",
                x.ExpectedDate,
                x.CropSeasonStage!.SeasonalStage != null ? x.CropSeasonStage.SeasonalStage.StageName : x.CropSeasonStage.StageName,
                x.CropSeasonStage.CropSeasonId,
                x.EnforcementLevel.ToString(),
                x.DueWindowStart,
                x.DueWindowEnd,
                x.ComplianceStatus.ToString(),
                x.OccurrenceNumber,
                context.CareTasks.Where(t => t.ExpectedCareId == x.Id
                        && t.ExpectedCareOccurrenceNumber == x.OccurrenceNumber
                        && t.CropSeasonId == x.CropSeasonStage.CropSeasonId
                        && t.CropSeasonStageId == x.CropSeasonStageId
                        && t.MemberOrchardId == x.CropSeasonStage.CropSeason!.Zone!.MemberOrchardId
                        && t.Status != CareTaskStatus.Cancelled)
                    .OrderByDescending(t => t.Status == CareTaskStatus.PendingScheduling).ThenBy(t => t.Id)
                    .Select(t => (Guid?)t.Id).FirstOrDefault(),
                context.CareTasks.Where(t => t.ExpectedCareId == x.Id
                        && t.ExpectedCareOccurrenceNumber == x.OccurrenceNumber
                        && t.CropSeasonId == x.CropSeasonStage.CropSeasonId
                        && t.CropSeasonStageId == x.CropSeasonStageId
                        && t.MemberOrchardId == x.CropSeasonStage.CropSeason!.Zone!.MemberOrchardId
                        && t.Status != CareTaskStatus.Cancelled)
                    .OrderByDescending(t => t.Status == CareTaskStatus.PendingScheduling).ThenBy(t => t.Id)
                    .Select(t => t.Status.ToString()).FirstOrDefault()))
            .SingleOrDefaultAsync(ct);

        return care is null ? null : new SafeRecordDetailResponse(
            RecordTypeWhitelist.ExpectedCare, care.Id, care.CareType, care.ComplianceStatus, ExpectedCare: care);
    }

    private async Task<SafeRecordDetailResponse?> GetInputCampaignDetailAsync(
        Guid recordId, Guid userId, bool isHtx, CancellationToken ct)
    {
        if (!isHtx)
        {
            var hasActiveOrchard = await context.MemberOrchards.AsNoTracking()
                .AnyAsync(o => o.OwnerId == userId && o.Status == HQSCare.Domain.Enums.OrchardStatus.Active, ct);
            if (!hasActiveOrchard)
            {
                return null;
            }
        }

        var campaign = await context.InputCampaigns.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == recordId, ct);

        if (campaign is null)
        {
            return null;
        }

        if (!isHtx && campaign.Status == HQSCare.Domain.Enums.InputCampaignStatus.Draft)
        {
            return null;
        }

        var itemsBaseQuery = context.CampaignItems.AsNoTracking()
            .Where(ci => ci.InputCampaignId == recordId);

        var totalItemsCount = await itemsBaseQuery.CountAsync(ct);

        var itemDetails = await itemsBaseQuery
            .OrderBy(ci => ci.InputProduct != null ? ci.InputProduct.ProductName : string.Empty)
            .ThenBy(ci => ci.Id)
            .Take(20)
            .Select(ci => new SafeCampaignItemDetailResponse(
                ci.Id,
                ci.InputProduct != null ? ci.InputProduct.ProductName : "Item",
                ci.Unit != null ? ci.Unit.Name : "Unit",
                ci.InputDemands.Sum(d => (decimal?)d.RequestedQuantity) ?? 0m,
                ci.InputDemands.Sum(d => d.AllocatedQuantity) ?? 0m,
                ci.PurchasedQuantity ?? 0m,
                ci.SupplierDeliveryLines.Sum(l => (decimal?)l.ReceivedQuantity) ?? 0m,
                ci.InputHandoverLines.Sum(hl => (decimal?)hl.HandoverQuantity) ?? 0m,
                ci.InputHandoverLines
                    .Where(hl => hl.InputHandover != null && hl.InputHandover.Status == HandoverStatus.Confirmed)
                    .Sum(hl => (decimal?)(hl.ReceivedQuantity ?? hl.HandoverQuantity)) ?? 0m))
            .ToListAsync(ct);

        return new SafeRecordDetailResponse(
            RecordTypeWhitelist.InputCampaign,
            campaign.Id,
            campaign.CampaignName,
            campaign.Status.ToString(),
            InputCampaign: new SafeInputCampaignDetailResponse(
                campaign.Id,
                campaign.CampaignName,
                campaign.Status.ToString(),
                campaign.RegistrationStartDate,
                campaign.RegistrationDeadline,
                totalItemsCount,
                itemDetails));
    }

    private async Task<SafeRecordDetailResponse?> GetOutputContractDetailAsync(
        Guid recordId, bool isHtx, CancellationToken ct)
    {
        if (!isHtx)
        {
            return null;
        }

        var contract = await context.OutputContracts.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == recordId, ct);

        if (contract is null)
        {
            return null;
        }

        var progress = await DashboardContractProgressQueries.LoadAsync(context, [contract.Id], ct);

        return new SafeRecordDetailResponse(
            RecordTypeWhitelist.OutputContract,
            contract.Id,
            contract.ContractCode,
            contract.Status.ToString(),
            OutputContract: new SafeOutputContractDetailResponse(
                contract.Id,
                contract.ContractCode,
                contract.Status.ToString(),
                contract.ExpiryDate,
                progress[contract.Id]));
    }

    private Task<SafeRecordDetailResponse?> GetSupplyRequestTargetAsync(Guid id, Guid actorId, bool isHtx, CancellationToken ct) =>
        context.OrchardSupplyRequests.AsNoTracking().Where(r => r.Id == id && (isHtx ||
            (r.Status == HQSCare.Domain.Enums.SupplyRequestStatus.Published || r.Status == HQSCare.Domain.Enums.SupplyRequestStatus.Closed && r.PublishedDate != null) && context.MemberOrchards.Any(o => o.OwnerId == actorId && o.Status == HQSCare.Domain.Enums.OrchardStatus.Active)))
            .Select(r => new SafeRecordDetailResponse(RecordTypeWhitelist.OrchardSupplyRequest, r.Id, r.RequestCode, r.Status.ToString(),
                null, null, null, null, null, null, null, null, null, null,
                new SafeSupplyRequestDetailResponse(r.Id, r.RequestCode, r.Status.ToString(), r.PublishedDate), null)).SingleOrDefaultAsync(ct);

    private Task<SafeRecordDetailResponse?> GetDeliveryLotTargetAsync(Guid id, Guid actorId, bool isHtx, CancellationToken ct) =>
        context.DeliveryLots.AsNoTracking().Where(l => l.Id == id && (isHtx || l.MemberOrchard!.OwnerId == actorId))
            .Select(l => new SafeRecordDetailResponse(RecordTypeWhitelist.DeliveryLot, l.Id, l.LotCode, l.Status.ToString(),
                null, null, null, null, null, null, null, null, null, null, null,
                new SafeDeliveryLotDetailResponse(l.Id, l.MemberOrchardId, l.SupplyRequestItemId, l.LotCode,
                    l.DeliveredQuantity, l.AcceptedQuantity, l.RejectedQuantity, l.Status.ToString()))).SingleOrDefaultAsync(ct);

    private Task<SafeRecordDetailResponse?> GetAllocationDetailAsync(Guid id, Guid actorId, CancellationToken ct) =>
        context.ContractAllocations.AsNoTracking().Where(a => a.Id == id && a.MemberOrchard!.OwnerId == actorId)
            .Select(a => new SafeRecordDetailResponse(RecordTypeWhitelist.ContractAllocation, a.Id, "Supply Allocation", "Allocated",
                null, null, null, null, null, null, null, null, null,
                new SafeContractAllocationDetailResponse(a.Id, a.MemberOrchardId, a.SupplyRequestItemId, a.AllocatedQuantity, a.AllocationDate)))
            .SingleOrDefaultAsync(ct);

    private async Task<SafeRecordDetailResponse?> GetSupplementaryRequestDetailAsync(
        Guid recordId, Guid userId, bool isHtx, CancellationToken ct)
    {
        var req = await context.SupplementaryRequests.AsNoTracking()
            .Include(x => x.MemberOrchard)
            .FirstOrDefaultAsync(x => x.Id == recordId, ct);

        if (req is null)
        {
            return null;
        }

        if (!isHtx && req.MemberOrchard?.OwnerId != userId)
        {
            return null;
        }

        return new SafeRecordDetailResponse(
            RecordTypeWhitelist.SupplementaryRequest,
            req.Id,
            "Supplementary Request",
            req.Status.ToString(),
            SupplementaryRequest: new SafeSupplementaryRequestDetailResponse(
                req.Id,
                $"SR-{req.Id:N}"[..10],
                req.Status.ToString(),
                req.AdditionalQuantity,
                req.Notes,
                req.MemberOrchardId));
    }

    private async Task<SafeRecordDetailResponse?> GetSeasonProductionSummaryDetailAsync(
        Guid recordId, Guid userId, bool isHtx, CancellationToken ct)
    {
        var summary = await context.SeasonProductionSummaries.AsNoTracking()
            .Include(x => x.CropSeason!)
                .ThenInclude(cs => cs.Zone!)
                    .ThenInclude(z => z.MemberOrchard)
            .FirstOrDefaultAsync(x => x.Id == recordId, ct);

        if (summary is null)
        {
            return null;
        }

        if (!isHtx && summary.CropSeason?.Zone?.MemberOrchard?.OwnerId != userId)
        {
            return null;
        }

        return new SafeRecordDetailResponse(
            RecordTypeWhitelist.SeasonProductionSummary,
            summary.Id,
            summary.CropSeason?.SeasonName ?? "Season Summary",
            summary.IsPublished ? "Published" : "Draft",
            SeasonProductionSummary: new SafeSeasonProductionSummaryDetailResponse(
                summary.Id,
                summary.CropSeasonId,
                summary.CropSeason?.SeasonName ?? string.Empty,
                summary.TotalYield,
                summary.PublishedAt));
    }
}

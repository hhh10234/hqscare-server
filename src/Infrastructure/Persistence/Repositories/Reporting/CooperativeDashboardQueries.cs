using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CooperativeDashboardQueries(ApplicationDbContext context, OrchardProtocolRollout? protocolRollout = null)
    : ICooperativeDashboardQueries
{
    public async Task<CooperativeCoordinationDashboardResponse> GetDashboardAsync(
        DateOnly asOfDate,
        int boundedLimit,
        CancellationToken ct = default)
    {
        // 1. Active input campaigns (Open, RegistrationClosed, Purchased)
        var activeCampaignStatuses = new[]
        {
            InputCampaignStatus.Open,
            InputCampaignStatus.RegistrationClosed,
            InputCampaignStatus.Purchased
        };

        var activeCampaignsQuery = context.InputCampaigns.AsNoTracking()
            .Where(ic => activeCampaignStatuses.Contains(ic.Status));

        var activeCampaignsCount = await activeCampaignsQuery.CountAsync(ct);

        var activeCampaignIds = await activeCampaignsQuery.Select(ic => ic.Id).ToListAsync(ct);

        var activeCampaignItems = await activeCampaignsQuery
            .OrderByDescending(ic => ic.CreatedAt)
            .ThenByDescending(ic => ic.Id)
            .Take(boundedLimit)
            .Select(ic => new CooperativeCampaignSummaryResponse(
                ic.Id,
                ic.CampaignName,
                ic.Status.ToString(),
                DateOnly.FromDateTime(ic.CreatedAt.DateTime),
                ic.RegistrationDeadline,
                ic.CampaignItems.Count))
            .ToListAsync(ct);

        // 2. Input Demand Summary grouped by item/unit across active campaigns (GBR-91/SPEC §9.1 / F3)
        var campaignItemsBaseQuery = context.CampaignItems.AsNoTracking()
            .Where(ci => activeCampaignIds.Contains(ci.InputCampaignId));

        var totalItemsCount = await campaignItemsBaseQuery.CountAsync(ct);

        var itemDemands = await campaignItemsBaseQuery
            .OrderBy(ci => ci.InputProduct != null ? ci.InputProduct.ProductName : string.Empty)
            .ThenBy(ci => ci.Id)
            .Take(boundedLimit)
            .Select(ci => new CooperativeCampaignItemDemandSummaryResponse(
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
                    .Sum(hl => (decimal?)(hl.ReceivedQuantity ?? hl.HandoverQuantity)) ?? 0m,
                ci.InputCampaignId,
                ci.InputCampaign != null ? ci.InputCampaign.CampaignName : string.Empty))
            .ToListAsync(ct);

        var participatingOrchardsCount = await context.InputDemands.AsNoTracking()
            .Where(id => activeCampaignIds.Contains(id.InputCampaignId))
            .Select(id => id.MemberOrchardId)
            .Distinct()
            .CountAsync(ct);

        var inputDemandKpi = new CooperativeInputDemandKpiResponse(
            activeCampaignsCount,
            participatingOrchardsCount,
            totalItemsCount,
            itemDemands);

        // 3. Output contracts & fulfillment strictly from QC AcceptedQuantity (GBR-29)
        var contractsQuery = context.OutputContracts.AsNoTracking()
            .Include(oc => oc.ContractItems);

        var contractsCount = await contractsQuery.CountAsync(ct);
        var contractsList = await contractsQuery
            .OrderByDescending(oc => oc.SigningDate)
            .ThenByDescending(oc => oc.Id)
            .Take(boundedLimit)
            .ToListAsync(ct);

        var contractIds = contractsList.Select(c => c.Id).ToList();

        var acceptedMap = await context.DeliveryLots.AsNoTracking()
            .Where(dl => dl.AcceptedQuantity.HasValue
                         && dl.SupplyRequestItem != null
                         && dl.SupplyRequestItem.ContractItem != null
                         && contractIds.Contains(dl.SupplyRequestItem.ContractItem.OutputContractId))
            .GroupBy(dl => dl.SupplyRequestItem!.ContractItem!.OutputContractId)
            .Select(g => new { OutputContractId = g.Key, TotalAccepted = g.Sum(dl => dl.AcceptedQuantity!.Value) })
            .ToDictionaryAsync(x => x.OutputContractId, x => x.TotalAccepted, ct);

        var contractItems = contractsList.Select(oc => new CooperativeContractSummaryResponse(
            oc.Id,
            oc.ContractCode,
            oc.BuyerName,
            oc.Status.ToString(),
            oc.SigningDate,
            oc.ExpiryDate,
            oc.ContractItems.Sum(ci => ci.RequiredQuantity),
            acceptedMap.GetValueOrDefault(oc.Id, 0m)))
            .ToList();

        // 4. Open supplementary requests
        var suppQuery = context.SupplementaryRequests.AsNoTracking()
            .Where(sr => sr.Status == SupplementaryRequestStatus.Open);

        var suppCount = await suppQuery.CountAsync(ct);
        var suppItems = await suppQuery
            .OrderByDescending(sr => sr.RequestDate)
            .ThenByDescending(sr => sr.Id)
            .Take(boundedLimit)
            .Select(sr => new CooperativeSupplementaryRequestSummaryResponse(
                sr.Id,
                sr.ContractItemId,
                sr.Status.ToString(),
                sr.AdditionalQuantity,
                null,
                sr.Notes,
                sr.CreatedAt))
            .ToListAsync(ct);

        // 5. Published summaries section (SPEC §9.2)
        var publishedQuery = context.SeasonProductionSummaries.AsNoTracking()
            .Include(s => s.CropSeason)
                .ThenInclude(cs => cs!.Zone)
                    .ThenInclude(z => z!.MemberOrchard)
            .Where(s => s.IsPublished && s.CropSeason != null && s.CropSeason.Zone != null && s.CropSeason.Zone.MemberOrchard != null);

        var publishedCount = await publishedQuery.CountAsync(ct);
        var publishedItems = await publishedQuery
            .OrderByDescending(s => s.PublishedAt)
            .ThenByDescending(s => s.Id)
            .Take(boundedLimit)
            .Select(s => new PublishedSeasonSummaryResponse(
                s.Id,
                s.CropSeasonId,
                s.CropSeason!.SeasonName,
                s.CropSeason.Zone!.MemberOrchard!.OrchardName,
                s.TotalYield,
                s.PublicationDate,
                s.PublishedAt))
            .ToListAsync(ct);

        // 6. Unpublished Orchards (active member orchards without published summary - orchard level only per GBR-04/102/116)
        var unpublishedQuery = context.MemberOrchards.AsNoTracking()
            .Where(o => o.Status == OrchardStatus.Active
                         && !context.SeasonProductionSummaries.Any(s => s.CropSeason != null && s.CropSeason.Zone != null && s.CropSeason.Zone.MemberOrchardId == o.Id && s.IsPublished));

        var unpublishedCount = await unpublishedQuery.CountAsync(ct);
        var unpublishedItems = await unpublishedQuery
            .OrderBy(o => o.OrchardName)
            .ThenByDescending(o => o.Id)
            .Take(boundedLimit)
            .Select(o => new UnpublishedOrchardSummaryResponse(
                o.Id,
                o.OrchardName))
            .ToListAsync(ct);

        var lookaheadEnd = asOfDate.AddDays(7);

        var enabled = protocolRollout?.Enabled == true;
        var published = EffectiveProtocolQuery.Published(context, enabled, asOfDate, null);
        var publishedProtocolsCount = await published.AsNoTracking().CountAsync(ct);

        var grants = EffectiveProtocolQuery.UniqueCurrentGrants(context, asOfDate, null);
        var transitioned = EffectiveProtocolQuery.FinalVarieties(context);
        var pendingAcknowledgments = context.ProtocolAdoptions.AsNoTracking()
            .Where(a => a.AdoptionStatus == ProtocolAdoptionStatus.PendingAcknowledgment)
            .Where(a => (!enabled && !transitioned.Contains(a.VarietyLifecycle!.VarietyId)) ||
                grants.Any(grant => grant.VarietyLifecycleId == a.VarietyLifecycleId && grant.MemberOrchardId == a.MemberOrchardId));

        var pendingAdoptionAcknowledgmentsCount = await pendingAcknowledgments.CountAsync(ct);

        var upcomingMandatoryCareCount = await context.ExpectedCares.AsNoTracking()
            .CountAsync(e => e.EnforcementLevel == CareEnforcementLevel.Mandatory
                          && e.CropSeasonStage != null
                          && e.CropSeasonStage.CropSeason != null
                          && e.CropSeasonStage.CropSeason.Status == CropSeasonStatus.Active
                          && e.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                          && e.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                          && e.DueWindowStart <= lookaheadEnd
                          && e.DueWindowEnd >= asOfDate,
                ct);

        var overdueMandatoryCareCount = await context.ExpectedCares.AsNoTracking()
            .CountAsync(e => e.EnforcementLevel == CareEnforcementLevel.Mandatory
                          && e.CropSeasonStage != null
                          && e.CropSeasonStage.CropSeason != null
                          && e.CropSeasonStage.CropSeason.Status == CropSeasonStatus.Active
                          && e.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                          && e.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                          && e.DueWindowEnd < asOfDate,
                ct);

        var pendingProtocolExceptionsCount = await context.CarePlanAdjustments.AsNoTracking()
            .CountAsync(a => a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview
                          && a.Status == CarePlanAdjustmentStatus.Pending,
                ct);

        var activePhiWarningsCount = await context.HarvestRecords.AsNoTracking()
            .CountAsync(h => h.HasPhiWarning
                          && h.CropSeason != null
                          && h.CropSeason.Status == CropSeasonStatus.Active,
                ct);

        var protocolGovernance = new ProtocolGovernanceSummaryResponse(
            PublishedProtocolsCount: publishedProtocolsCount,
            PendingAdoptionAcknowledgmentsCount: pendingAdoptionAcknowledgmentsCount,
            UpcomingMandatoryCareCount: upcomingMandatoryCareCount,
            OverdueMandatoryCareCount: overdueMandatoryCareCount,
            PendingProtocolExceptionsCount: pendingProtocolExceptionsCount,
            ActivePhiWarningsCount: activePhiWarningsCount);

        return new CooperativeCoordinationDashboardResponse(
            asOfDate,
            inputDemandKpi,
            new BoundedIndicatorSectionResponse<CooperativeCampaignSummaryResponse>(activeCampaignsCount, activeCampaignItems),
            new BoundedIndicatorSectionResponse<CooperativeContractSummaryResponse>(contractsCount, contractItems),
            new BoundedIndicatorSectionResponse<CooperativeSupplementaryRequestSummaryResponse>(suppCount, suppItems),
            new BoundedIndicatorSectionResponse<PublishedSeasonSummaryResponse>(publishedCount, publishedItems),
            new BoundedIndicatorSectionResponse<UnpublishedOrchardSummaryResponse>(unpublishedCount, unpublishedItems),
            protocolGovernance);
    }

    public async Task<PaginatedList<CooperativeIndicatorItemResponse>> GetIndicatorItemsAsync(
        string indicator,
        DateOnly asOfDate,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        return indicator switch
        {
            CooperativeDashboardIndicators.ActiveCampaigns => await GetPagedCampaignsAsync(indicator, pageNumber, pageSize, ct),
            CooperativeDashboardIndicators.OutputContracts or CooperativeDashboardIndicators.ContractFulfillment => await GetPagedContractsAsync(indicator, pageNumber, pageSize, ct),
            CooperativeDashboardIndicators.OpenSupplementaryRequests => await GetPagedSuppRequestsAsync(indicator, pageNumber, pageSize, ct),
            CooperativeDashboardIndicators.PublishedSummaries => await GetPagedPublishedSummariesAsync(indicator, pageNumber, pageSize, ct),
            CooperativeDashboardIndicators.UnpublishedOrchards => await GetPagedUnpublishedOrchardsAsync(indicator, pageNumber, pageSize, ct),
            CooperativeDashboardIndicators.ItemDemands => await GetPagedItemDemandsAsync(indicator, pageNumber, pageSize, ct),
            _ => new PaginatedList<CooperativeIndicatorItemResponse>([], 0, pageNumber, pageSize)
        };
    }

    private async Task<PaginatedList<CooperativeIndicatorItemResponse>> GetPagedItemDemandsAsync(
        string indicator, int pageNumber, int pageSize, CancellationToken ct)
    {
        var activeStatuses = new[]
        {
            InputCampaignStatus.Open,
            InputCampaignStatus.RegistrationClosed,
            InputCampaignStatus.Purchased
        };

        var activeCampaignIdsQuery = context.InputCampaigns.AsNoTracking()
            .Where(ic => activeStatuses.Contains(ic.Status))
            .Select(ic => ic.Id);

        var baseQuery = context.CampaignItems.AsNoTracking()
            .Where(ci => activeCampaignIdsQuery.Contains(ci.InputCampaignId));

        var total = await baseQuery.CountAsync(ct);
        var skip = (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue);

        var items = await baseQuery
            .OrderBy(ci => ci.InputProduct != null ? ci.InputProduct.ProductName : string.Empty)
            .ThenBy(ci => ci.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(ci => new
            {
                ci.Id,
                ProductName = ci.InputProduct != null ? ci.InputProduct.ProductName : "Item",
                UnitName = ci.Unit != null ? ci.Unit.Name : "Unit",
                Requested = ci.InputDemands.Sum(d => (decimal?)d.RequestedQuantity) ?? 0m,
                Allocated = ci.InputDemands.Sum(d => d.AllocatedQuantity) ?? 0m,
                Purchased = ci.PurchasedQuantity ?? 0m,
                SupplierReceived = ci.SupplierDeliveryLines.Sum(l => (decimal?)l.ReceivedQuantity) ?? 0m,
                HandedOver = ci.InputHandoverLines.Sum(hl => (decimal?)hl.HandoverQuantity) ?? 0m,
                ConfirmedReceived = ci.InputHandoverLines
                    .Where(hl => hl.InputHandover != null && hl.InputHandover.Status == HandoverStatus.Confirmed)
                    .Sum(hl => (decimal?)(hl.ReceivedQuantity ?? hl.HandoverQuantity)) ?? 0m,
                ci.InputCampaignId,
                CampaignName = ci.InputCampaign != null ? ci.InputCampaign.CampaignName : string.Empty
            })
            .ToListAsync(ct);

        var dtoList = items.Select(x => new CooperativeIndicatorItemResponse(
            indicator,
            x.Id,
            x.ProductName,
            "Active",
            null,
            $"{x.CampaignName} ({x.UnitName})",
            $"Req: {x.Requested}, Alloc: {x.Allocated}, Pur: {x.Purchased}, Rec: {x.SupplierReceived}, Handover: {x.HandedOver}, Confirmed: {x.ConfirmedReceived}",
            new CooperativeCampaignItemDemandSummaryResponse(
                x.Id,
                x.ProductName,
                x.UnitName,
                x.Requested,
                x.Allocated,
                x.Purchased,
                x.SupplierReceived,
                x.HandedOver,
                x.ConfirmedReceived,
                x.InputCampaignId,
                x.CampaignName)))
            .ToList();

        return new PaginatedList<CooperativeIndicatorItemResponse>(dtoList, total, pageNumber, pageSize);
    }

    private async Task<PaginatedList<CooperativeIndicatorItemResponse>> GetPagedCampaignsAsync(
        string indicator, int pageNumber, int pageSize, CancellationToken ct)
    {
        var activeStatuses = new[]
        {
            InputCampaignStatus.Open,
            InputCampaignStatus.RegistrationClosed,
            InputCampaignStatus.Purchased
        };

        var query = context.InputCampaigns.AsNoTracking()
            .Where(ic => activeStatuses.Contains(ic.Status));

        var total = await query.CountAsync(ct);
        var skip = (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue);

        var items = await query
            .OrderByDescending(ic => ic.CreatedAt)
            .ThenByDescending(ic => ic.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(ic => new CooperativeIndicatorItemResponse(
                indicator,
                ic.Id,
                ic.CampaignName,
                ic.Status.ToString(),
                DateOnly.FromDateTime(ic.CreatedAt.DateTime),
                $"Deadline: {ic.RegistrationDeadline}",
                $"Items: {ic.CampaignItems.Count}"))
            .ToListAsync(ct);

        return new PaginatedList<CooperativeIndicatorItemResponse>(items, total, pageNumber, pageSize);
    }

    private async Task<PaginatedList<CooperativeIndicatorItemResponse>> GetPagedContractsAsync(
        string indicator, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = context.OutputContracts.AsNoTracking()
            .Include(oc => oc.ContractItems);

        var total = await query.CountAsync(ct);
        var skip = (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue);

        var contracts = await query
            .OrderByDescending(oc => oc.SigningDate)
            .ThenByDescending(oc => oc.Id)
            .Skip(skip)
            .Take(pageSize)
            .ToListAsync(ct);

        var contractIds = contracts.Select(c => c.Id).ToList();

        var acceptedMap = await context.DeliveryLots.AsNoTracking()
            .Where(dl => dl.AcceptedQuantity.HasValue
                         && dl.SupplyRequestItem != null
                         && dl.SupplyRequestItem.ContractItem != null
                         && contractIds.Contains(dl.SupplyRequestItem.ContractItem.OutputContractId))
            .GroupBy(dl => dl.SupplyRequestItem!.ContractItem!.OutputContractId)
            .Select(g => new { OutputContractId = g.Key, TotalAccepted = g.Sum(dl => dl.AcceptedQuantity!.Value) })
            .ToDictionaryAsync(x => x.OutputContractId, x => x.TotalAccepted, ct);

        var items = contracts.Select(oc => new CooperativeIndicatorItemResponse(
            indicator,
            oc.Id,
            oc.ContractCode,
            oc.Status.ToString(),
            oc.SigningDate,
            oc.BuyerName,
            $"Accepted: {acceptedMap.GetValueOrDefault(oc.Id, 0m)} / {oc.ContractItems.Sum(ci => ci.RequiredQuantity)}"))
            .ToList();

        return new PaginatedList<CooperativeIndicatorItemResponse>(items, total, pageNumber, pageSize);
    }

    private async Task<PaginatedList<CooperativeIndicatorItemResponse>> GetPagedSuppRequestsAsync(
        string indicator, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = context.SupplementaryRequests.AsNoTracking()
            .Where(sr => sr.Status == SupplementaryRequestStatus.Open);

        var total = await query.CountAsync(ct);
        var skip = (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue);

        var items = await query
            .OrderByDescending(sr => sr.RequestDate)
            .ThenByDescending(sr => sr.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(sr => new CooperativeIndicatorItemResponse(
                indicator,
                sr.Id,
                "Supplementary Request",
                sr.Status.ToString(),
                sr.RequestDate,
                $"Quantity: {sr.AdditionalQuantity}",
                sr.Notes))
            .ToListAsync(ct);

        return new PaginatedList<CooperativeIndicatorItemResponse>(items, total, pageNumber, pageSize);
    }

    private async Task<PaginatedList<CooperativeIndicatorItemResponse>> GetPagedPublishedSummariesAsync(
        string indicator, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = context.SeasonProductionSummaries.AsNoTracking()
            .Include(s => s.CropSeason)
                .ThenInclude(cs => cs!.Zone)
                    .ThenInclude(z => z!.MemberOrchard)
            .Where(s => s.IsPublished && s.CropSeason != null && s.CropSeason.Zone != null && s.CropSeason.Zone.MemberOrchard != null);

        var total = await query.CountAsync(ct);
        var skip = (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue);

        var items = await query
            .OrderByDescending(s => s.PublishedAt)
            .ThenByDescending(s => s.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(s => new CooperativeIndicatorItemResponse(
                indicator,
                s.Id,
                s.CropSeason!.SeasonName,
                "Published",
                s.PublicationDate,
                s.CropSeason.Zone!.MemberOrchard!.OrchardName,
                $"Total Yield: {s.TotalYield} kg"))
            .ToListAsync(ct);

        return new PaginatedList<CooperativeIndicatorItemResponse>(items, total, pageNumber, pageSize);
    }

    private async Task<PaginatedList<CooperativeIndicatorItemResponse>> GetPagedUnpublishedOrchardsAsync(
        string indicator, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = context.MemberOrchards.AsNoTracking()
            .Where(o => o.Status == OrchardStatus.Active
                         && !context.SeasonProductionSummaries.Any(s => s.CropSeason != null && s.CropSeason.Zone != null && s.CropSeason.Zone.MemberOrchardId == o.Id && s.IsPublished));

        var total = await query.CountAsync(ct);
        var skip = (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue);

        var items = await query
            .OrderBy(o => o.OrchardName)
            .ThenByDescending(o => o.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(o => new CooperativeIndicatorItemResponse(
                indicator,
                o.Id,
                o.OrchardName,
                "Unshared",
                null,
                null,
                "No published summaries"))
            .ToListAsync(ct);

        return new PaginatedList<CooperativeIndicatorItemResponse>(items, total, pageNumber, pageSize);
    }
}

using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.InputCoordination;
using HQSCare.Application.Features.InputCoordination.Common;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InputCoordinationQueries(ApplicationDbContext context, ICurrentUser user, TimeProvider clock)
    : IInputCoordinationQueries
{
    private bool IsRepresentative => user.IsInRole(Roles.CooperativeRepresentative);
    private IQueryable<InputCampaign> VisibleCampaigns()
    {
        var representative = IsRepresentative;
        return context.InputCampaigns.AsNoTracking().Where(x => representative || x.Status != InputCampaignStatus.Draft);
    }
    private IQueryable<InputHandover> VisibleHandovers()
    {
        var representative = IsRepresentative;
        var actor = user.Id;
        return context.InputHandovers.AsNoTracking().Where(x => representative || x.MemberOrchard!.OwnerId == actor);
    }
    private static async Task<PaginatedList<T>> PageAsync<T>(IQueryable<T> query, int pageNumber, int pageSize, CancellationToken ct)
    {
        var count = await query.CountAsync(ct);
        var offset = checked((int)(((long)pageNumber - 1) * pageSize));
        var items = await query.Skip(offset).Take(pageSize).ToListAsync(ct);
        return new PaginatedList<T>(items, count, pageNumber, pageSize);
    }
    private async Task<Result<PaginatedList<T>>> CampaignPageAsync<T>(Guid campaignId, int pageNumber, int pageSize, IQueryable<T> query, CancellationToken ct)
    {
        if (!await VisibleCampaigns().AnyAsync(x => x.Id == campaignId, ct))
        {
            return Result.Failure<PaginatedList<T>>(InputCampaignErrors.NotFound(campaignId));
        }

        return Result.Success(await PageAsync(query, pageNumber, pageSize, ct));
    }
    private Expression<Func<InputDemand, InputDemandResponse>> DemandProjection => d =>
        new InputDemandResponse(d.Id, d.CampaignItemId, d.MemberOrchardId,
            d.MemberOrchard!.OrchardName, d.RequestedQuantity, d.AllocatedQuantity, d.RegistrationDate, InputCoordinationVersion.Create(d.Id, context.ChangeHistories.Count(a => a.EntityType == "InputDemand" && a.EntityId == d.Id), d.CreatedAt, d.ModifiedAt));
    private static readonly Expression<Func<SupplierDelivery, SupplierDeliveryResponse>> DeliveryProjection = d =>
        new SupplierDeliveryResponse(d.Id, d.InputCampaignId, d.DeliveryReference, d.DeliveryDate, d.Note, d.SupplierDeliveryLines.Count);
    private Expression<Func<InputHandover, InputHandoverResponse>> HandoverProjection => h =>
        new InputHandoverResponse(h.Id, h.InputCampaignId, h.MemberOrchardId,
            h.MemberOrchard!.OrchardName, h.HandoverCode, h.HandoverDate, h.Notes, h.Status,
            h.ConfirmedBy, h.ConfirmedAt, InputCoordinationVersion.Create(h.Id, context.ChangeHistories.Count(a => a.EntityType == "InputHandover" && a.EntityId == h.Id), h.CreatedAt, h.ModifiedAt), h.InputHandoverLines.Count);

    public async Task<Result<PaginatedList<CampaignSummaryResponse>>> GetCampaignsAsync(
        int pageNumber, int pageSize, string? searchTerm, InputCampaignStatus? status, InputCampaignMode? mode, CancellationToken ct)
    {
        var today = clock.GetVietnamToday();
        var query = VisibleCampaigns();
        if (status.HasValue)
        {
            query = query.Where(x =>
            (x.Status == InputCampaignStatus.Open && x.RegistrationDeadline < today ? InputCampaignStatus.RegistrationClosed : x.Status) == status.Value);
        }

        if (mode.HasValue)
        {
            query = query.Where(x => x.Mode == mode.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim();
            query = query.Where(x => x.CampaignName.Contains(term) || x.CampaignCode.Contains(term));
        }
        return Result.Success(await PageAsync(query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Select(x => new CampaignSummaryResponse(x.Id, x.CampaignName, x.Mode, x.Status,
                x.Status == InputCampaignStatus.Open && x.RegistrationDeadline < today ? InputCampaignStatus.RegistrationClosed : x.Status,
                x.RegistrationDeadline, InputCoordinationVersion.Create(x.Id, context.ChangeHistories.Count(a => a.EntityType == "InputCampaign" && a.EntityId == x.Id), x.CreatedAt, x.ModifiedAt), x.CampaignCode, x.RegistrationStartDate, x.ExpectedDeliveryDate)), pageNumber, pageSize, ct));
    }
    public async Task<Result<CampaignDetailResponse>> GetCampaignAsync(Guid id, CancellationToken ct)
    {
        var today = clock.GetVietnamToday();
        var detail = await VisibleCampaigns().Where(x => x.Id == id)
            .Select(x => new CampaignDetailResponse(x.Id, x.CampaignName, x.Mode, x.Status,
                x.Status == InputCampaignStatus.Open && x.RegistrationDeadline < today ? InputCampaignStatus.RegistrationClosed : x.Status,
                x.RegistrationDeadline, x.SupplierArrangement, x.DeliveryWindowNote, x.Notes, InputCoordinationVersion.Create(x.Id, context.ChangeHistories.Count(a => a.EntityType == "InputCampaign" && a.EntityId == x.Id), x.CreatedAt, x.ModifiedAt), today, x.CampaignCode, x.RegistrationStartDate, x.ExpectedDeliveryDate)).FirstOrDefaultAsync(ct);
        return detail is null ? Result.Failure<CampaignDetailResponse>(InputCampaignErrors.NotFound(id)) : Result.Success(detail);
    }
    public async Task<Result<PaginatedList<CampaignItemResponse>>> GetItemsAsync(Guid campaignId, int pageNumber, int pageSize, CancellationToken ct) =>
        await CampaignPageAsync(campaignId, pageNumber, pageSize, context.CampaignItems.AsNoTracking().Where(x => x.InputCampaignId == campaignId)
            .OrderBy(x => x.Id).Select(x => new CampaignItemResponse(x.Id, x.InputProductId, x.InputProduct!.ProductName,
                x.UnitId, x.Unit!.Code, x.Unit.Name, x.EstimatedUnitPrice, x.OfferedQuantity, x.PurchasedQuantity,
                x.UnitPrice, x.SupplierReference, x.ExpectedDeliveryDate)
            {
                StockUnitIdAtPublication = x.StockUnitIdSnapshot,
                ConversionFactorAtPublication = x.ConversionFactorSnapshot
            }), ct);

    private async Task<Result<PaginatedList<InputDemandResponse>>> DemandPageAsync(
        Guid campaignId, int pageNumber, int pageSize, Guid? campaignItemId, Guid? targetOrchardId, bool mine, CancellationToken ct)
    {
        if (!mine && !IsRepresentative)
        {
            return Result.Failure<PaginatedList<InputDemandResponse>>(InputCampaignErrors.NotFound(campaignId));
        }

        if (mine && targetOrchardId.HasValue && !await context.MemberOrchards.AnyAsync(x => x.Id == targetOrchardId.Value && x.OwnerId == user.Id, ct))
        {
            return Result.Failure<PaginatedList<InputDemandResponse>>(MemberOrchardErrors.NotFound(targetOrchardId.Value));
        }
        var query = context.InputDemands.AsNoTracking().Where(x => x.InputCampaignId == campaignId && x.RequestedQuantity > 0m);
        if (mine)
        {
            var actor = user.Id;
            query = query.Where(x => x.MemberOrchard!.OwnerId == actor);
        }
        if (campaignItemId.HasValue)
        {
            query = query.Where(x => x.CampaignItemId == campaignItemId.Value);
        }

        if (targetOrchardId.HasValue)
        {
            query = query.Where(x => x.MemberOrchardId == targetOrchardId.Value);
        }

        return await CampaignPageAsync(campaignId, pageNumber, pageSize, query.OrderBy(x => x.Id).Select(DemandProjection), ct);
    }
    public async Task<Result<PaginatedList<InputDemandResponse>>> GetMyDemandsAsync(Guid campaignId, int pageNumber, int pageSize, Guid? campaignItemId, Guid? targetOrchardId, CancellationToken ct) =>
        await DemandPageAsync(campaignId, pageNumber, pageSize, campaignItemId, targetOrchardId, true, ct);
    public async Task<Result<PaginatedList<InputDemandResponse>>> GetDemandsAsync(Guid campaignId, int pageNumber, int pageSize, Guid? campaignItemId, Guid? targetOrchardId, CancellationToken ct) =>
        await DemandPageAsync(campaignId, pageNumber, pageSize, campaignItemId, targetOrchardId, false, ct);
    public async Task<Result<PaginatedList<InputDemandResponse>>> GetAllocationsAsync(Guid campaignId, int pageNumber, int pageSize, Guid? campaignItemId, Guid? targetOrchardId, CancellationToken ct) =>
        await DemandPageAsync(campaignId, pageNumber, pageSize, campaignItemId, targetOrchardId, false, ct);

    public async Task<Result<PaginatedList<CampaignItemBalanceResponse>>> GetSummaryAsync(Guid campaignId, int pageNumber, int pageSize, Guid? campaignItemId, CancellationToken ct)
    {
        if (!IsRepresentative)
        {
            return Result.Failure<PaginatedList<CampaignItemBalanceResponse>>(InputCampaignErrors.NotFound(campaignId));
        }

        var query = context.CampaignItems.AsNoTracking().Where(x => x.InputCampaignId == campaignId);
        if (campaignItemId.HasValue)
        {
            query = query.Where(x => x.Id == campaignItemId.Value);
        }

        return await CampaignPageAsync(campaignId, pageNumber, pageSize, query.OrderBy(x => x.Id).Select(SummaryProjection), ct);
    }
    internal static readonly Expression<Func<CampaignItem, CampaignItemBalanceResponse>> SummaryProjection = x => new CampaignItemBalanceResponse(
            x.Id, x.InputProduct!.ProductName, x.UnitId, x.Unit!.Name,
            x.InputDemands.Sum(d => (decimal?)d.RequestedQuantity) ?? 0m,
            x.InputDemands.Where(d => d.RequestedQuantity > 0m).Sum(d => d.AllocatedQuantity) ?? 0m, x.PurchasedQuantity,
            x.SupplierDeliveryLines.Sum(d => (decimal?)d.ReceivedQuantity) ?? 0m,
            x.InputHandoverLines.Sum(h => (decimal?)h.HandoverQuantity) ?? 0m,
            x.InputHandoverLines.Where(h => h.InputHandover!.Status == HandoverStatus.Confirmed).Sum(h => h.ReceivedQuantity) ?? 0m,
            x.PurchasedQuantity - (x.InputDemands.Where(d => d.RequestedQuantity > 0m).Sum(d => d.AllocatedQuantity) ?? 0m),
            (x.SupplierDeliveryLines.Sum(d => (decimal?)d.ReceivedQuantity) ?? 0m) - (x.InputHandoverLines.Sum(h => (decimal?)h.HandoverQuantity) ?? 0m));

    public async Task<Result<PaginatedList<SupplierDeliveryResponse>>> GetDeliveriesAsync(Guid campaignId, int pageNumber, int pageSize, CancellationToken ct)
    {
        if (!IsRepresentative)
        {
            return Result.Failure<PaginatedList<SupplierDeliveryResponse>>(InputCampaignErrors.NotFound(campaignId));
        }

        return await CampaignPageAsync(campaignId, pageNumber, pageSize, context.SupplierDeliveries.AsNoTracking().Where(x => x.InputCampaignId == campaignId)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Select(DeliveryProjection), ct);
    }
    public async Task<Result<SupplierDeliveryResponse>> GetDeliveryAsync(Guid campaignId, Guid id, CancellationToken ct)
    {
        if (!IsRepresentative)
        {
            return Result.Failure<SupplierDeliveryResponse>(SupplierDeliveryErrors.NotFound(id));
        }

        var dto = await context.SupplierDeliveries.AsNoTracking().Where(x => x.Id == id && x.InputCampaignId == campaignId)
            .Select(DeliveryProjection).FirstOrDefaultAsync(ct);
        return dto is null ? Result.Failure<SupplierDeliveryResponse>(SupplierDeliveryErrors.NotFound(id)) : Result.Success(dto);
    }
    public async Task<Result<PaginatedList<SupplierDeliveryLineResponse>>> GetDeliveryLinesAsync(Guid campaignId, Guid id, int pageNumber, int pageSize, CancellationToken ct)
    {
        if (!IsRepresentative || !await context.SupplierDeliveries.AnyAsync(x => x.Id == id && x.InputCampaignId == campaignId, ct))
        {
            return Result.Failure<PaginatedList<SupplierDeliveryLineResponse>>(SupplierDeliveryErrors.NotFound(id));
        }

        var query = context.SupplierDeliveryLines.AsNoTracking().Where(x => x.SupplierDeliveryId == id).OrderBy(x => x.Id)
            .Select(x => new SupplierDeliveryLineResponse(x.Id, x.CampaignItemId, x.CampaignItem!.InputProduct!.ProductName,
                x.CampaignItem.UnitId, x.CampaignItem.Unit!.Name, x.ReceivedQuantity, x.Note));
        return Result.Success(await PageAsync(query, pageNumber, pageSize, ct));
    }
    public async Task<Result<PaginatedList<InputHandoverResponse>>> GetHandoversAsync(
        int pageNumber, int pageSize, Guid? campaignId, Guid? targetOrchardId, HandoverStatus? handoverStatus, CancellationToken ct)
    {
        if (!IsRepresentative && targetOrchardId.HasValue && !await context.MemberOrchards.AnyAsync(x => x.Id == targetOrchardId.Value && x.OwnerId == user.Id, ct))
        {
            return Result.Failure<PaginatedList<InputHandoverResponse>>(MemberOrchardErrors.NotFound(targetOrchardId.Value));
        }
        var query = VisibleHandovers();
        if (campaignId.HasValue)
        {
            query = query.Where(x => x.InputCampaignId == campaignId.Value);
        }

        if (targetOrchardId.HasValue)
        {
            query = query.Where(x => x.MemberOrchardId == targetOrchardId.Value);
        }

        if (handoverStatus.HasValue)
        {
            query = query.Where(x => x.Status == handoverStatus.Value);
        }

        return Result.Success(await PageAsync(query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Select(HandoverProjection), pageNumber, pageSize, ct));
    }
    public async Task<Result<InputHandoverResponse>> GetHandoverAsync(Guid id, CancellationToken ct)
    {
        var dto = await VisibleHandovers().Where(x => x.Id == id).Select(HandoverProjection).FirstOrDefaultAsync(ct);
        return dto is null ? Result.Failure<InputHandoverResponse>(InputHandoverErrors.NotFound(id)) : Result.Success(dto);
    }
    public async Task<Result<PaginatedList<InputHandoverLineResponse>>> GetHandoverLinesAsync(Guid id, int pageNumber, int pageSize, CancellationToken ct)
    {
        if (!await VisibleHandovers().AnyAsync(x => x.Id == id, ct))
        {
            return Result.Failure<PaginatedList<InputHandoverLineResponse>>(InputHandoverErrors.NotFound(id));
        }

        return Result.Success(await PageAsync(context.InputHandoverLines.AsNoTracking().Where(x => x.InputHandoverId == id).OrderBy(x => x.Id)
            .Select(x => new InputHandoverLineResponse(x.Id, x.CampaignItemId, x.CampaignItem!.InputProduct!.ProductName,
                x.CampaignItem.UnitId, x.CampaignItem.Unit!.Name, x.HandoverQuantity, x.ReceivedQuantity, x.DiscrepancyReason,
                context.InventoryMovements.Where(m => m.SourceType == MovementSourceType.CooperativeHandover && m.SourceReferenceId == x.Id).OrderBy(m => m.Id).Select(m => (Guid?)m.InventoryItemId).FirstOrDefault(),
                context.InventoryMovements.Where(m => m.SourceType == MovementSourceType.CooperativeHandover && m.SourceReferenceId == x.Id).OrderBy(m => m.Id).Select(m => (decimal?)m.Quantity).FirstOrDefault(),
                context.InventoryMovements.Where(m => m.SourceType == MovementSourceType.CooperativeHandover && m.SourceReferenceId == x.Id).OrderBy(m => m.Id).Select(m => m.UnitPrice).FirstOrDefault())
            {
                InputProductId = x.CampaignItem.InputProductId,
                StockUnitIdAtPublication = x.CampaignItem.StockUnitIdSnapshot,
                ConversionFactorAtPublication = x.CampaignItem.ConversionFactorSnapshot
            }), pageNumber, pageSize, ct));
    }

    public async Task<Result<CampaignExportResponse>> ExportDemandSummaryAsync(Guid campaignId, CancellationToken ct)
    {
        if (!IsRepresentative ||
            !await context.InputCampaigns.AsNoTracking().AnyAsync(c => c.Id == campaignId, ct))
        {
            return Result.Failure<CampaignExportResponse>(InputCampaignErrors.NotFound(campaignId));
        }

        var file = new FileStream(Path.Combine(Path.GetTempPath(), $"hqscare-export-{Guid.NewGuid():N}.csv"),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        try
        {
            await using (var writer = new StreamWriter(file, new UTF8Encoding(true), leaveOpen: true))
            {
                await writer.WriteLineAsync("ItemId,ProductName,Unit,RequestedTotal,AllocatedTotal,PurchasedQuantity,SupplierReceivedTotal,HandedOverTotal,ConfirmedReceivedTotal,UnallocatedQuantity,RemainingSupplierStock".AsMemory(), ct);
                const int batchSize = 100;
                for (var offset = 0; ; offset += batchSize)
                {
                    var items = await context.CampaignItems.AsNoTracking().Where(x => x.InputCampaignId == campaignId)
                        .OrderBy(x => x.Id).Skip(offset).Take(batchSize)
                        .Select(SummaryProjection).ToListAsync(ct);
                    foreach (var item in items)
                    {
                        var columns = new[] { item.Id.ToString(), Escape(item.ProductName), Escape(item.UnitName),
                            Number(item.RequestedTotal), Number(item.AllocatedTotal), Number(item.PurchasedQuantity),
                            Number(item.SupplierReceivedTotal), Number(item.HandedOverTotal), Number(item.ConfirmedReceivedTotal),
                            Number(item.UnallocatedQuantity), Number(item.RemainingSupplierStock) };
                        await writer.WriteLineAsync(string.Join(',', columns).AsMemory(), ct);
                    }
                    if (items.Count < batchSize)
                    {
                        break;
                    }
                }
                await writer.FlushAsync(ct);
            }
            file.Position = 0;
            return Result.Success(new CampaignExportResponse(file, $"campaign-{campaignId}-demand-summary.csv", "text/csv; charset=utf-8"));
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    private static string Number(decimal? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    internal static string Escape(string value)
    {
        var trimmed = value.TrimStart();
        if (trimmed.Length > 0 && ("=+-@".Contains(trimmed[0]) || value[0] is '\t' or '\r' or '\n'))
        {
            value = "'" + value;
        }
        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}

using System.Linq.Expressions;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.InputCoordination;
using HQSCare.Application.Features.InputCoordination.DTOs;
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
    private static async Task<PaginatedList<T>> PageAsync<T>(IQueryable<T> query, InputCoordinationPage page, CancellationToken ct)
    {
        var count = await query.CountAsync(ct);
        var offset = checked((int)(((long)page.PageNumber - 1) * page.PageSize));
        var items = await query.Skip(offset).Take(page.PageSize).ToListAsync(ct);
        return new PaginatedList<T>(items, count, page.PageNumber, page.PageSize);
    }
    private async Task<Result<PaginatedList<T>>> CampaignPageAsync<T>(Guid campaignId, InputCoordinationPage page, IQueryable<T> query, CancellationToken ct)
    {
        if (!await VisibleCampaigns().AnyAsync(x => x.Id == campaignId, ct))
        {
            return Result.Failure<PaginatedList<T>>(InputCampaignErrors.NotFound(campaignId));
        }

        return Result.Success(await PageAsync(query, page, ct));
    }
    private Expression<Func<InputDemand, InputDemandDto>> DemandProjection => d =>
        new InputDemandDto(d.Id, d.CampaignItemId, d.MemberOrchardId, d.MemberOrchard!.OrchardCode,
            d.MemberOrchard.OrchardName, d.RequestedQuantity, d.AllocatedQuantity, d.RegistrationDate, InputCoordinationVersion.Create(d.Id, context.ChangeHistories.Count(a => a.EntityType == "InputDemand" && a.EntityId == d.Id), d.CreatedAt, d.ModifiedAt));
    private static readonly Expression<Func<SupplierDelivery, SupplierDeliveryDto>> DeliveryProjection = d =>
        new SupplierDeliveryDto(d.Id, d.InputCampaignId, d.DeliveryReference, d.DeliveryDate, d.Note, d.SupplierDeliveryLines.Count);
    private Expression<Func<InputHandover, InputHandoverDto>> HandoverProjection => h =>
        new InputHandoverDto(h.Id, h.InputCampaignId, h.MemberOrchardId, h.MemberOrchard!.OrchardCode,
            h.MemberOrchard.OrchardName, h.HandoverCode, h.HandoverDate, h.Notes, h.Status,
            h.ConfirmedBy, h.ConfirmedAt, InputCoordinationVersion.Create(h.Id, context.ChangeHistories.Count(a => a.EntityType == "InputHandover" && a.EntityId == h.Id), h.CreatedAt, h.ModifiedAt), h.InputHandoverLines.Count);

    public async Task<Result<PaginatedList<CampaignSummaryDto>>> GetCampaignsAsync(InputCoordinationPage page, CancellationToken ct)
    {
        var today = clock.GetVietnamToday();
        var query = VisibleCampaigns();
        if (page.Status.HasValue)
        {
            query = query.Where(x =>
            (x.Status == InputCampaignStatus.Open && x.RegistrationDeadline < today ? InputCampaignStatus.RegistrationClosed : x.Status) == page.Status.Value);
        }

        if (page.Mode.HasValue)
        {
            query = query.Where(x => x.Mode == page.Mode.Value);
        }

        if (!string.IsNullOrWhiteSpace(page.SearchTerm))
        {
            var term = page.SearchTerm.Trim();
            query = query.Where(x => x.CampaignName.Contains(term) || x.CampaignCode.Contains(term));
        }
        return Result.Success(await PageAsync(query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Select(x => new CampaignSummaryDto(x.Id, x.CampaignName, x.Mode, x.Status,
                x.Status == InputCampaignStatus.Open && x.RegistrationDeadline < today ? InputCampaignStatus.RegistrationClosed : x.Status,
                x.RegistrationDeadline, InputCoordinationVersion.Create(x.Id, context.ChangeHistories.Count(a => a.EntityType == "InputCampaign" && a.EntityId == x.Id), x.CreatedAt, x.ModifiedAt), x.CampaignCode, x.RegistrationStartDate, x.ExpectedDeliveryDate)), page, ct));
    }
    public async Task<Result<CampaignDetailDto>> GetCampaignAsync(Guid id, CancellationToken ct)
    {
        var today = clock.GetVietnamToday();
        var detail = await VisibleCampaigns().Where(x => x.Id == id)
            .Select(x => new CampaignDetailDto(x.Id, x.CampaignName, x.Mode, x.Status,
                x.Status == InputCampaignStatus.Open && x.RegistrationDeadline < today ? InputCampaignStatus.RegistrationClosed : x.Status,
                x.RegistrationDeadline, x.SupplierArrangement, x.DeliveryWindowNote, x.Notes, InputCoordinationVersion.Create(x.Id, context.ChangeHistories.Count(a => a.EntityType == "InputCampaign" && a.EntityId == x.Id), x.CreatedAt, x.ModifiedAt), today, x.CampaignCode, x.RegistrationStartDate, x.ExpectedDeliveryDate)).FirstOrDefaultAsync(ct);
        return detail is null ? Result.Failure<CampaignDetailDto>(InputCampaignErrors.NotFound(id)) : Result.Success(detail);
    }
    public async Task<Result<PaginatedList<CampaignItemDto>>> GetItemsAsync(Guid campaignId, InputCoordinationPage page, CancellationToken ct) =>
        await CampaignPageAsync(campaignId, page, context.CampaignItems.AsNoTracking().Where(x => x.InputCampaignId == campaignId)
            .OrderBy(x => x.Id).Select(x => new CampaignItemDto(x.Id, x.InputProductId, x.InputProduct!.ProductName,
                x.UnitId, x.Unit!.Code, x.Unit.Name, x.EstimatedUnitPrice, x.OfferedQuantity, x.PurchasedQuantity,
                x.UnitPrice, x.SupplierReference, x.ExpectedDeliveryDate)), ct);

    private async Task<Result<PaginatedList<InputDemandDto>>> DemandPageAsync(Guid campaignId, InputCoordinationPage page, bool mine, CancellationToken ct)
    {
        if (!mine && !IsRepresentative)
        {
            return Result.Failure<PaginatedList<InputDemandDto>>(InputCampaignErrors.NotFound(campaignId));
        }

        if (mine && page.TargetOrchardId.HasValue && !await context.MemberOrchards.AnyAsync(x => x.Id == page.TargetOrchardId.Value && x.OwnerId == user.Id, ct))
        {
            return Result.Failure<PaginatedList<InputDemandDto>>(MemberOrchardErrors.NotFound(page.TargetOrchardId.Value));
        }
        var query = context.InputDemands.AsNoTracking().Where(x => x.InputCampaignId == campaignId && x.RequestedQuantity > 0m);
        if (mine)
        {
            var actor = user.Id;
            query = query.Where(x => x.MemberOrchard!.OwnerId == actor);
        }
        if (page.CampaignItemId.HasValue)
        {
            query = query.Where(x => x.CampaignItemId == page.CampaignItemId.Value);
        }

        if (page.TargetOrchardId.HasValue)
        {
            query = query.Where(x => x.MemberOrchardId == page.TargetOrchardId.Value);
        }

        return await CampaignPageAsync(campaignId, page, query.OrderBy(x => x.Id).Select(DemandProjection), ct);
    }
    public async Task<Result<PaginatedList<InputDemandDto>>> GetMyDemandsAsync(Guid campaignId, InputCoordinationPage page, CancellationToken ct) =>
        await DemandPageAsync(campaignId, page, true, ct);
    public async Task<Result<PaginatedList<InputDemandDto>>> GetDemandsAsync(Guid campaignId, InputCoordinationPage page, CancellationToken ct) =>
        await DemandPageAsync(campaignId, page, false, ct);
    public async Task<Result<PaginatedList<InputDemandDto>>> GetAllocationsAsync(Guid campaignId, InputCoordinationPage page, CancellationToken ct) =>
        await DemandPageAsync(campaignId, page, false, ct);

    public async Task<Result<PaginatedList<CampaignItemBalanceDto>>> GetSummaryAsync(Guid campaignId, InputCoordinationPage page, CancellationToken ct)
    {
        if (!IsRepresentative)
        {
            return Result.Failure<PaginatedList<CampaignItemBalanceDto>>(InputCampaignErrors.NotFound(campaignId));
        }

        var query = context.CampaignItems.AsNoTracking().Where(x => x.InputCampaignId == campaignId);
        if (page.CampaignItemId.HasValue)
        {
            query = query.Where(x => x.Id == page.CampaignItemId.Value);
        }

        return await CampaignPageAsync(campaignId, page, query.OrderBy(x => x.Id).Select(SummaryProjection), ct);
    }
    internal static readonly Expression<Func<CampaignItem, CampaignItemBalanceDto>> SummaryProjection = x => new CampaignItemBalanceDto(
            x.Id, x.InputProduct!.ProductName, x.UnitId, x.Unit!.Name,
            x.InputDemands.Sum(d => (decimal?)d.RequestedQuantity) ?? 0m,
            x.InputDemands.Where(d => d.RequestedQuantity > 0m).Sum(d => d.AllocatedQuantity) ?? 0m, x.PurchasedQuantity,
            x.SupplierDeliveryLines.Sum(d => (decimal?)d.ReceivedQuantity) ?? 0m,
            x.InputHandoverLines.Sum(h => (decimal?)h.HandoverQuantity) ?? 0m,
            x.InputHandoverLines.Where(h => h.InputHandover!.Status == HandoverStatus.Confirmed).Sum(h => h.ReceivedQuantity) ?? 0m,
            x.PurchasedQuantity - (x.InputDemands.Where(d => d.RequestedQuantity > 0m).Sum(d => d.AllocatedQuantity) ?? 0m),
            (x.SupplierDeliveryLines.Sum(d => (decimal?)d.ReceivedQuantity) ?? 0m) - (x.InputHandoverLines.Sum(h => (decimal?)h.HandoverQuantity) ?? 0m));

    public async Task<Result<PaginatedList<SupplierDeliveryDto>>> GetDeliveriesAsync(Guid campaignId, InputCoordinationPage page, CancellationToken ct)
    {
        if (!IsRepresentative)
        {
            return Result.Failure<PaginatedList<SupplierDeliveryDto>>(InputCampaignErrors.NotFound(campaignId));
        }

        return await CampaignPageAsync(campaignId, page, context.SupplierDeliveries.AsNoTracking().Where(x => x.InputCampaignId == campaignId)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Select(DeliveryProjection), ct);
    }
    public async Task<Result<SupplierDeliveryDto>> GetDeliveryAsync(Guid campaignId, Guid id, CancellationToken ct)
    {
        if (!IsRepresentative)
        {
            return Result.Failure<SupplierDeliveryDto>(SupplierDeliveryErrors.NotFound(id));
        }

        var dto = await context.SupplierDeliveries.AsNoTracking().Where(x => x.Id == id && x.InputCampaignId == campaignId)
            .Select(DeliveryProjection).FirstOrDefaultAsync(ct);
        return dto is null ? Result.Failure<SupplierDeliveryDto>(SupplierDeliveryErrors.NotFound(id)) : Result.Success(dto);
    }
    public async Task<Result<PaginatedList<SupplierDeliveryLineDto>>> GetDeliveryLinesAsync(Guid campaignId, Guid id, InputCoordinationPage page, CancellationToken ct)
    {
        if (!IsRepresentative || !await context.SupplierDeliveries.AnyAsync(x => x.Id == id && x.InputCampaignId == campaignId, ct))
        {
            return Result.Failure<PaginatedList<SupplierDeliveryLineDto>>(SupplierDeliveryErrors.NotFound(id));
        }

        var query = context.SupplierDeliveryLines.AsNoTracking().Where(x => x.SupplierDeliveryId == id).OrderBy(x => x.Id)
            .Select(x => new SupplierDeliveryLineDto(x.Id, x.CampaignItemId, x.CampaignItem!.InputProduct!.ProductName,
                x.CampaignItem.UnitId, x.CampaignItem.Unit!.Name, x.ReceivedQuantity, x.Note));
        return Result.Success(await PageAsync(query, page, ct));
    }
    public async Task<Result<PaginatedList<InputHandoverDto>>> GetHandoversAsync(InputCoordinationPage page, CancellationToken ct)
    {
        if (!IsRepresentative && page.TargetOrchardId.HasValue && !await context.MemberOrchards.AnyAsync(x => x.Id == page.TargetOrchardId.Value && x.OwnerId == user.Id, ct))
        {
            return Result.Failure<PaginatedList<InputHandoverDto>>(MemberOrchardErrors.NotFound(page.TargetOrchardId.Value));
        }
        var query = VisibleHandovers();
        if (page.CampaignId.HasValue)
        {
            query = query.Where(x => x.InputCampaignId == page.CampaignId.Value);
        }

        if (page.TargetOrchardId.HasValue)
        {
            query = query.Where(x => x.MemberOrchardId == page.TargetOrchardId.Value);
        }

        if (page.HandoverStatus.HasValue)
        {
            query = query.Where(x => x.Status == page.HandoverStatus.Value);
        }

        return Result.Success(await PageAsync(query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Select(HandoverProjection), page, ct));
    }
    public async Task<Result<InputHandoverDto>> GetHandoverAsync(Guid id, CancellationToken ct)
    {
        var dto = await VisibleHandovers().Where(x => x.Id == id).Select(HandoverProjection).FirstOrDefaultAsync(ct);
        return dto is null ? Result.Failure<InputHandoverDto>(InputHandoverErrors.NotFound(id)) : Result.Success(dto);
    }
    public async Task<Result<PaginatedList<InputHandoverLineDto>>> GetHandoverLinesAsync(Guid id, InputCoordinationPage page, CancellationToken ct)
    {
        if (!await VisibleHandovers().AnyAsync(x => x.Id == id, ct))
        {
            return Result.Failure<PaginatedList<InputHandoverLineDto>>(InputHandoverErrors.NotFound(id));
        }

        return Result.Success(await PageAsync(context.InputHandoverLines.AsNoTracking().Where(x => x.InputHandoverId == id).OrderBy(x => x.Id)
            .Select(x => new InputHandoverLineDto(x.Id, x.CampaignItemId, x.CampaignItem!.InputProduct!.ProductName,
                x.CampaignItem.UnitId, x.CampaignItem.Unit!.Name, x.HandoverQuantity, x.ReceivedQuantity, x.DiscrepancyReason,
                context.InventoryMovements.Where(m => m.SourceType == MovementSourceType.CooperativeHandover && m.SourceReferenceId == x.Id).OrderBy(m => m.Id).Select(m => (Guid?)m.InventoryItemId).FirstOrDefault(),
                context.InventoryMovements.Where(m => m.SourceType == MovementSourceType.CooperativeHandover && m.SourceReferenceId == x.Id).OrderBy(m => m.Id).Select(m => (decimal?)m.Quantity).FirstOrDefault(),
                context.InventoryMovements.Where(m => m.SourceType == MovementSourceType.CooperativeHandover && m.SourceReferenceId == x.Id).OrderBy(m => m.Id).Select(m => m.UnitPrice).FirstOrDefault())), page, ct));
    }
}

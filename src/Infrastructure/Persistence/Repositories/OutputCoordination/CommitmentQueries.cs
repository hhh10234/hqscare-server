using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CommitmentQueries(ApplicationDbContext db) : ICommitmentQueries
{
    private static readonly Expression<Func<OutputCommitment, OutputCommitmentDetailResponse>> _projection = c =>
        new OutputCommitmentDetailResponse(c.Id, c.MemberOrchardId, c.SupplyRequestItemId, c.CommittedQuantity,
            c.CommitmentDate, c.CommittedAt, c.Notes, c.DeletedAt, c.RowVersion, c.AcceptedTermsVersion, c.SupplyRequestItem!.TermsVersion,
            c.DeletedAt == null && c.AcceptedTermsVersion < c.SupplyRequestItem.TermsVersion, c.AcceptedQualityCriteria, c.AcceptedMemberPurchasePrice,
            c.AcceptedServiceFeePerUnit);

    public async Task<Result<OutputCommitmentDetailResponse>> GetDetailAsync(Guid orchardId, Guid id, Guid actorId, CancellationToken ct)
    {
        if (!await db.MemberOrchards.AsNoTracking().AnyAsync(o => o.Id == orchardId && o.OwnerId == actorId, ct))
        {
            return Result.Failure<OutputCommitmentDetailResponse>(MemberOrchardErrors.NotFound(orchardId));
        }
        var detail = await db.OutputCommitments.AsNoTracking().Where(c => c.Id == id && c.MemberOrchardId == orchardId)
            .Select(_projection).SingleOrDefaultAsync(ct);
        return detail is null ? Result.Failure<OutputCommitmentDetailResponse>(OutputCommitmentErrors.NotFound(id)) : Result.Success(detail);
    }

    public async Task<Result<PaginatedList<OutputCommitmentDetailResponse>>> GetPagedAsync(Guid orchardId, Guid actorId,
        Guid? supplyRequestItemId, int pageNumber, int pageSize, CancellationToken ct)
    {
        if (!await db.MemberOrchards.AsNoTracking().AnyAsync(o => o.Id == orchardId && o.OwnerId == actorId, ct))
        {
            return Result.Failure<PaginatedList<OutputCommitmentDetailResponse>>(MemberOrchardErrors.NotFound(orchardId));
        }
        var query = db.OutputCommitments.AsNoTracking().Where(c => c.MemberOrchardId == orchardId && c.DeletedAt == null &&
            (supplyRequestItemId == null || c.SupplyRequestItemId == supplyRequestItemId));
        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(c => c.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize).Select(_projection).ToListAsync(ct);
        return Result.Success(new PaginatedList<OutputCommitmentDetailResponse>(items, count, pageNumber, pageSize));
    }

    private async Task<bool> ContractExistsAsync(Guid contractId, Guid? itemId, CancellationToken ct) =>
        await db.OutputContracts.AsNoTracking().AnyAsync(c => c.Id == contractId &&
            (itemId == null || c.ContractItems.Any(i => i.Id == itemId)), ct);

    public async Task<Result<ContractCommitmentSummaryResponse>> GetContractSummaryAsync(Guid contractId, Guid? itemId, DateOnly today, CancellationToken ct)
    {
        if (!await ContractExistsAsync(contractId, itemId, ct))
        {
            return Result.Failure<ContractCommitmentSummaryResponse>(OutputContractErrors.NotFound(contractId));
        }
        var items = await db.ContractItems.AsNoTracking().Where(i => i.OutputContractId == contractId && (itemId == null || i.Id == itemId))
            .OrderBy(i => i.Id).Select(i => new
            {
                i.Id, i.UnitId, i.RequiredQuantity,
                Total = db.OutputCommitments.Where(c => c.DeletedAt == null && c.SupplyRequestItem!.ContractItemId == i.Id)
                    .Sum(c => (decimal?)c.CommittedQuantity) ?? 0m,
                Awaiting = db.OutputCommitments.Where(c => c.DeletedAt == null && c.SupplyRequestItem!.ContractItemId == i.Id &&
                    c.AcceptedTermsVersion < c.SupplyRequestItem.TermsVersion).Sum(c => (decimal?)c.CommittedQuantity) ?? 0m,
                Orchards = db.OutputCommitments.Where(c => c.DeletedAt == null && c.SupplyRequestItem!.ContractItemId == i.Id)
                    .Select(c => c.MemberOrchardId).Distinct().Count(),
                Provisional = db.SupplyRequestItems.Any(s => s.ContractItemId == i.Id && s.ResponseDeadline >= today &&
                    s.OrchardSupplyRequest!.Status == SupplyRequestStatus.Published)
            }).Select(i => new ContractCommitmentItemSummaryResponse(i.Id, i.UnitId, i.RequiredQuantity, i.Total,
                i.RequiredQuantity > i.Total ? i.RequiredQuantity - i.Total : 0m,
                i.Total > i.RequiredQuantity ? i.Total - i.RequiredQuantity : 0m, i.Provisional, i.Awaiting, i.Orchards)).ToListAsync(ct);
        return Result.Success(new ContractCommitmentSummaryResponse(contractId, items));
    }

    public async Task<Result<PaginatedList<OrchardCommitmentDetailResponse>>> GetContractPagedAsync(Guid contractId, Guid? itemId, Guid? orchardId,
        int pageNumber, int pageSize, CancellationToken ct)
    {
        if (!await ContractExistsAsync(contractId, itemId, ct))
        {
            return Result.Failure<PaginatedList<OrchardCommitmentDetailResponse>>(OutputContractErrors.NotFound(contractId));
        }
        var query = db.OutputCommitments.AsNoTracking().Where(c => c.DeletedAt == null &&
            c.SupplyRequestItem!.ContractItem!.OutputContractId == contractId && (itemId == null || c.SupplyRequestItem.ContractItemId == itemId) &&
            (orchardId == null || c.MemberOrchardId == orchardId));
        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(c => c.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(c => new OrchardCommitmentDetailResponse(c.Id, c.MemberOrchardId, c.SupplyRequestItemId, c.SupplyRequestItem!.ContractItemId,
                c.CommittedQuantity, c.CommitmentDate, c.CommittedAt, c.Notes, c.RowVersion, c.AcceptedTermsVersion,
                c.AcceptedTermsVersion < c.SupplyRequestItem.TermsVersion)).ToListAsync(ct);
        return Result.Success(new PaginatedList<OrchardCommitmentDetailResponse>(items, count, pageNumber, pageSize));
    }
}

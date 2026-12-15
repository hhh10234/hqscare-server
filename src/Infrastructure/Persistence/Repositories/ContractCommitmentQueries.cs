using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments;
using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ContractCommitmentQueries(ApplicationDbContext db) : IContractCommitmentQueries
{
    private async Task<bool> ExistsAsync(Guid contractId, Guid? itemId, CancellationToken ct) =>
        await db.OutputContracts.AsNoTracking().AnyAsync(c => c.Id == contractId &&
            (itemId == null || c.ContractItems.Any(i => i.Id == itemId)), ct);

    public async Task<Result<ContractCommitmentSummaryDto>> GetSummaryAsync(Guid contractId, Guid? itemId, DateOnly today, CancellationToken ct)
    {
        if (!await ExistsAsync(contractId, itemId, ct))
        {
            return Result.Failure<ContractCommitmentSummaryDto>(OutputContractErrors.NotFound(contractId));
        }
        var items = await db.ContractItems.AsNoTracking().Where(i => i.OutputContractId == contractId && (itemId == null || i.Id == itemId))
            .OrderBy(i => i.Id).Select(i => new
            {
                i.Id, i.UnitId, i.RequiredQuantity,
                Total = db.OutputCommitments.Where(c => c.DeletedAt == null && c.SupplyRequestItem!.ContractItemId == i.Id)
                    .Sum(c => (decimal?)c.CommittedQuantity) ?? 0m,
                Awaiting = db.OutputCommitments.Where(c => c.DeletedAt == null && c.SupplyRequestItem!.ContractItemId == i.Id &&
                    c.AcceptedTermsVersion < c.SupplyRequestItem.TermsVersion).Sum(c => (decimal?)c.CommittedQuantity) ?? 0m,
                Provisional = db.SupplyRequestItems.Any(s => s.ContractItemId == i.Id && s.ResponseDeadline >= today &&
                    s.OrchardSupplyRequest!.Status == HQSCare.Domain.Enums.SupplyRequestStatus.Published)
            }).Select(i => new ContractCommitmentItemSummaryDto(i.Id, i.UnitId, i.RequiredQuantity, i.Total,
                i.RequiredQuantity > i.Total ? i.RequiredQuantity - i.Total : 0m,
                i.Total > i.RequiredQuantity ? i.Total - i.RequiredQuantity : 0m, i.Provisional, i.Awaiting)).ToListAsync(ct);
        return Result.Success(new ContractCommitmentSummaryDto(contractId, items));
    }

    public async Task<Result<PaginatedList<OrchardCommitmentDetailDto>>> GetPagedAsync(Guid contractId, Guid? itemId, Guid? orchardId,
        int pageNumber, int pageSize, CancellationToken ct)
    {
        if (!await ExistsAsync(contractId, itemId, ct))
        {
            return Result.Failure<PaginatedList<OrchardCommitmentDetailDto>>(OutputContractErrors.NotFound(contractId));
        }
        var query = db.OutputCommitments.AsNoTracking().Where(c => c.DeletedAt == null &&
            c.SupplyRequestItem!.ContractItem!.OutputContractId == contractId && (itemId == null || c.SupplyRequestItem.ContractItemId == itemId) &&
            (orchardId == null || c.MemberOrchardId == orchardId));
        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(c => c.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(c => new OrchardCommitmentDetailDto(c.Id, c.MemberOrchardId, c.SupplyRequestItemId, c.SupplyRequestItem!.ContractItemId,
                c.CommittedQuantity, c.CommitmentDate, c.CommittedAt, c.Notes, c.RowVersion, c.AcceptedTermsVersion,
                c.AcceptedTermsVersion < c.SupplyRequestItem.TermsVersion)).ToListAsync(ct);
        return Result.Success(new PaginatedList<OrchardCommitmentDetailDto>(items, count, pageNumber, pageSize));
    }
}

using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments;
using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CommitmentQueries(ApplicationDbContext db) : ICommitmentQueries
{
    private static readonly Expression<Func<OutputCommitment, OutputCommitmentDetailDto>> _projection = c =>
        new OutputCommitmentDetailDto(c.Id, c.MemberOrchardId, c.SupplyRequestItemId, c.CommittedQuantity,
            c.CommitmentDate, c.CommittedAt, c.Notes, c.DeletedAt, c.RowVersion, c.AcceptedTermsVersion, c.SupplyRequestItem!.TermsVersion,
            c.DeletedAt == null && c.AcceptedTermsVersion < c.SupplyRequestItem.TermsVersion, c.AcceptedQualityCriteria, c.AcceptedMemberPurchasePrice);

    public async Task<Result<OutputCommitmentDetailDto>> GetDetailAsync(Guid orchardId, Guid id, Guid actorId, CancellationToken ct)
    {
        if (!await db.MemberOrchards.AsNoTracking().AnyAsync(o => o.Id == orchardId && o.OwnerId == actorId, ct))
        {
            return Result.Failure<OutputCommitmentDetailDto>(MemberOrchardErrors.NotFound(orchardId));
        }
        var detail = await db.OutputCommitments.AsNoTracking().Where(c => c.Id == id && c.MemberOrchardId == orchardId)
            .Select(_projection).SingleOrDefaultAsync(ct);
        return detail is null ? Result.Failure<OutputCommitmentDetailDto>(OutputCommitmentErrors.NotFound(id)) : Result.Success(detail);
    }

    public async Task<Result<PaginatedList<OutputCommitmentDetailDto>>> GetPagedAsync(Guid orchardId, Guid actorId,
        Guid? supplyRequestItemId, int pageNumber, int pageSize, CancellationToken ct)
    {
        if (!await db.MemberOrchards.AsNoTracking().AnyAsync(o => o.Id == orchardId && o.OwnerId == actorId, ct))
        {
            return Result.Failure<PaginatedList<OutputCommitmentDetailDto>>(MemberOrchardErrors.NotFound(orchardId));
        }
        var query = db.OutputCommitments.AsNoTracking().Where(c => c.MemberOrchardId == orchardId && c.DeletedAt == null &&
            (supplyRequestItemId == null || c.SupplyRequestItemId == supplyRequestItemId));
        var count = await query.CountAsync(ct);
        var items = await query.OrderBy(c => c.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize).Select(_projection).ToListAsync(ct);
        return Result.Success(new PaginatedList<OutputCommitmentDetailDto>(items, count, pageNumber, pageSize));
    }
}

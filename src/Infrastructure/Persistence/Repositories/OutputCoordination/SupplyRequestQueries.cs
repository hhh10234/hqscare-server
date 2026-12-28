using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.SupplyRequests;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class SupplyRequestQueries(ApplicationDbContext db) : ISupplyRequestQueries
{
    // Built from the context so the catalog joins stay inside the single SQL projection (no entity materialization).
    private Expression<Func<OrchardSupplyRequest, SupplyRequestDetailResponse>> Projection => r =>
        new SupplyRequestDetailResponse(r.Id, r.OutputContractId, r.RequestCode, r.Status, r.PublishedDate, r.Notes, r.RowVersion,
            r.SupplyRequestItems.OrderBy(i => i.Id)
                .Join(db.ContractItems, i => i.ContractItemId, c => c.Id, (i, c) => new { i, c })
                .Join(db.FruitTypes, x => x.c.FruitTypeId, f => f.Id, (x, f) => new { x.i, x.c, f })
                .Join(db.Units, x => x.c.UnitId, u => u.Id, (x, u) => new { x.i, x.c, x.f, u })
                .Select(x => new SupplyRequestItemResponse(x.i.Id, x.i.ContractItemId,
                    x.i.QuantityNeeded, x.i.QualityCriteria, x.i.ResponseDeadline, x.i.DeliveryDeadline, x.i.MemberPurchasePrice,
                    x.f.Id, x.f.Name,
                    x.c.VarietyId,
                    db.Varieties.Where(v => v.Id == x.c.VarietyId).Select(v => v.Name).FirstOrDefault(),
                    x.u.Id, x.u.Name, x.u.Code, x.c.Grade, x.i.TermsVersion) {
                        DowngradedMemberPrice = x.i.DowngradedMemberPrice, ServiceFeePerUnit = x.i.ServiceFeePerUnit
                    })
                .ToList()) { RegistrationClosedAt = r.RegistrationClosedAt };

    public Task<SupplyRequestDetailResponse?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct) =>
        db.OrchardSupplyRequests.AsNoTracking().Where(r => r.Id == id && (representative ||
            r.PublishedDate != null && db.MemberOrchards.Any(o => o.OwnerId == actorId && o.Status == OrchardStatus.Active)))
            .Select(Projection).SingleOrDefaultAsync(ct);

    public async Task<PaginatedList<SupplyRequestDetailResponse>> GetPagedAsync(Guid actorId, bool representative,
        SupplyRequestStatus? status, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = db.OrchardSupplyRequests.AsNoTracking().Where(r => (status == null || r.Status == status) &&
            (representative || r.PublishedDate != null &&
                db.MemberOrchards.Any(o => o.OwnerId == actorId && o.Status == OrchardStatus.Active)));
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id)
            .Skip((pageNumber - 1) * pageSize).Take(pageSize).Select(Projection).ToListAsync(ct);
        return new PaginatedList<SupplyRequestDetailResponse>(items, count, pageNumber, pageSize);
    }

    public async Task<IReadOnlyDictionary<Guid, SupplyRequestItemCatalogResponse>> GetItemCatalogAsync(IReadOnlyCollection<Guid> contractItemIds, CancellationToken ct)
    {
        var rows = await (from c in db.ContractItems.AsNoTracking()
                          where contractItemIds.Contains(c.Id)
                          join f in db.FruitTypes.AsNoTracking() on c.FruitTypeId equals f.Id
                          join u in db.Units.AsNoTracking() on c.UnitId equals u.Id
                          select new
                          {
                              c.Id,
                              Entry = new SupplyRequestItemCatalogResponse(f.Id, f.Name, c.VarietyId,
                                  db.Varieties.Where(v => v.Id == c.VarietyId).Select(v => v.Name).FirstOrDefault(),
                                  u.Id, u.Name, u.Code, c.Grade)
                          }).ToListAsync(ct);
        return rows.ToDictionary(r => r.Id, r => r.Entry);
    }
}

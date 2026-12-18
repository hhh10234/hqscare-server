using AutoMapper;
using AutoMapper.QueryableExtensions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class DeliveryLotQueries(ApplicationDbContext db, IPhiComplianceQueries phiComplianceQueries, IMapper mapper) : IDeliveryLotQueries
{

    public async Task<PaginatedList<DeliveryLotDetailResponse>> GetPagedAsync(Guid actorId, bool representative,
        DeliveryLotStatus? status, Guid? itemId, Guid? orchardId, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = db.DeliveryLots.AsNoTracking().Where(l => (representative || l.MemberOrchard!.OwnerId == actorId) &&
            (status == null || l.Status == status) && (itemId == null || l.SupplyRequestItem!.ContractItemId == itemId) &&
            (orchardId == null || l.MemberOrchardId == orchardId));
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(l => l.DeliveredAt).ThenBy(l => l.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .ProjectTo<DeliveryLotDetailResponse>(mapper.ConfigurationProvider).ToListAsync(ct);
        var targets = items.Select(l => new PhiAssessmentTarget(l.CropSeasonId, l.ZoneId, l.HarvestRecordId, l.Id, null)).ToArray();
        var assessments = await phiComplianceQueries.AssessBatchAsync(targets, ct);
        var assessed = items.Select((lot, index) => lot with { PhiAssessment = assessments[targets[index]] }).ToList();
        return new PaginatedList<DeliveryLotDetailResponse>(assessed, count, pageNumber, pageSize);
    }

    public async Task<DeliveryLotDetailResponse?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct)
    {
        var lot = await db.DeliveryLots.AsNoTracking().Where(l => l.Id == id && (representative || l.MemberOrchard!.OwnerId == actorId))
            .ProjectTo<DeliveryLotDetailResponse>(mapper.ConfigurationProvider).SingleOrDefaultAsync(ct);
        if (lot is null)
        {
            return null;
        }

        var assessment = await phiComplianceQueries.AssessAsync(lot.CropSeasonId, lot.ZoneId, lot.HarvestRecordId, lot.Id, null, ct);
        return lot with { PhiAssessment = assessment };
    }
}

using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Application.Features.DeliveryLots.DTOs;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class DeliveryLotQueries(ApplicationDbContext db, IPhiComplianceQueries phiComplianceQueries) : IDeliveryLotQueries
{
    private static readonly Expression<Func<DeliveryLot, DeliveryLotDetailDto>> ToDto = l => new(
        l.Id, l.LotCode, l.MemberOrchardId, l.SupplyRequestItemId, l.CropSeasonId,
        l.ZoneId, l.HarvestRecordId, l.SupplementaryRequestId, l.DeliveryDate, l.DeliveredQuantity, l.DeliveryInformation,
        l.DeliveredAt, l.Status, l.AcceptedQuantity, l.RejectedQuantity, l.QualityResult, l.Grade, l.RejectionReason,
        l.InspectedAt, l.InspectedBy, l.DeliveryTripReference, l.CancellationReason, l.CancelledAt, l.RowVersion)
    {
        ReceivedQuantity = l.ReceivedQuantity,
        ReceivedAt = l.ReceivedAt,
        WeighingNote = l.WeighingNote,
        ReceiptAcknowledgedAt = l.ReceiptAcknowledgedAt,
        ReceiptDisputeReason = l.ReceiptDisputeReason,
        ReceiptDisputedAt = l.ReceiptDisputedAt,
        DowngradedQuantity = l.DowngradedQuantity,
        ReturnedQuantity = l.ReturnedQuantity,
        DestroyedQuantity = l.DestroyedQuantity,
        DestructionReason = l.DestructionReason
    };

    public async Task<PaginatedList<DeliveryLotDetailDto>> GetPagedAsync(Guid actorId, bool representative,
        DeliveryLotStatus? status, Guid? itemId, Guid? orchardId, int pageNumber, int pageSize, CancellationToken ct)
    {
        var query = db.DeliveryLots.AsNoTracking().Where(l => (representative || l.MemberOrchard!.OwnerId == actorId) &&
            (status == null || l.Status == status) && (itemId == null || l.SupplyRequestItem!.ContractItemId == itemId) &&
            (orchardId == null || l.MemberOrchardId == orchardId));
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(l => l.DeliveredAt).ThenBy(l => l.Id).Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(ToDto).ToListAsync(ct);
        var targets = items.Select(l => new PhiAssessmentTarget(l.CropSeasonId, l.ZoneId, l.HarvestRecordId, l.Id, null)).ToArray();
        var assessments = await phiComplianceQueries.AssessBatchAsync(targets, ct);
        var assessed = items.Select((lot, index) => lot with { PhiAssessment = assessments[targets[index]] }).ToList();
        return new PaginatedList<DeliveryLotDetailDto>(assessed, count, pageNumber, pageSize);
    }

    public async Task<DeliveryLotDetailDto?> GetDetailAsync(Guid id, Guid actorId, bool representative, CancellationToken ct)
    {
        var lot = await db.DeliveryLots.AsNoTracking().Where(l => l.Id == id && (representative || l.MemberOrchard!.OwnerId == actorId))
            .Select(ToDto).SingleOrDefaultAsync(ct);
        if (lot is null)
        {
            return null;
        }

        var assessment = await phiComplianceQueries.AssessAsync(lot.CropSeasonId, lot.ZoneId, lot.HarvestRecordId, lot.Id, null, ct);
        return lot with { PhiAssessment = assessment };
    }
}

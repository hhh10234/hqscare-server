using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.Contracts;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class RecordDetailQueries
{
    private async Task<SafeRecordDetailResponse?> GetOutputCommitmentDetailAsync(
        Guid recordId, bool isHtx, CancellationToken ct)
    {
        if (!isHtx)
        {
            return null;
        }

        // A withdrawn commitment remains readable by exact ID; active-only totals are a separate concern.
        var commitment = await context.OutputCommitments.AsNoTracking()
            .Where(item => item.Id == recordId && item.SupplyRequestItem != null && item.SupplyRequestItem.ContractItem != null)
            .Select(item => new SafeOutputCommitmentDetailResponse(
                item.Id, item.MemberOrchardId, item.SupplyRequestItemId,
                item.SupplyRequestItem!.ContractItemId, item.SupplyRequestItem.ContractItem!.UnitId,
                item.CommittedQuantity, item.CommitmentDate, item.DeletedAt))
            .SingleOrDefaultAsync(ct);

        return commitment is null ? null : new SafeRecordDetailResponse(
            RecordTypeWhitelist.OutputCommitment, commitment.Id, "Output commitment",
            commitment.DeletedAt.HasValue ? "Withdrawn" : "Active", OutputCommitment: commitment);
    }
}

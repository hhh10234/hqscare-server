using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.HarvestGrades;

public interface IHarvestGradeQueries
{
    // The list is bounded by HarvestGrade.MaxGradesPerVariety (50 per orchard and variety).
    Task<IReadOnlyList<HarvestGradeResponse>> GetListAsync(
        Guid orchardId,
        Guid varietyId,
        HarvestGradeStatus? status,
        CancellationToken ct = default);

    Task<HarvestGradeResponse?> GetByIdAsync(Guid orchardId, Guid varietyId, Guid gradeId, CancellationToken ct = default);
}

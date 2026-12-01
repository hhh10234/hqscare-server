using HQSCare.Application.Features.HarvestGrades.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.HarvestGrades;

public interface IHarvestGradeQueries
{
    // The list is bounded by HarvestGrade.MaxGradesPerVariety (50 per orchard and variety).
    Task<IReadOnlyList<HarvestGradeDto>> GetListAsync(
        Guid orchardId,
        Guid varietyId,
        HarvestGradeStatus? status,
        CancellationToken ct = default);

    Task<HarvestGradeDto?> GetByIdAsync(Guid orchardId, Guid varietyId, Guid gradeId, CancellationToken ct = default);
}

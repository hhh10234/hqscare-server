using HQSCare.Application.Features.HarvestGrades;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.UnitTests.Features.HarvestGrades;

public sealed class FakeHarvestGradeRepository : IHarvestGradeRepository
{
    public List<HarvestGrade> Grades { get; } = [];
    public List<HarvestGrade> Added { get; } = [];
    public List<HarvestGrade> Removed { get; } = [];
    public HashSet<Guid> UsedGradeIds { get; } = [];
    public byte[]? LastOriginalRowVersion { get; private set; }
    public string? LastExistsByNameGradeName { get; private set; }
    public Guid? LastExistsByNameExcludeId { get; private set; }

    public Task<HarvestGrade?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Grades.FirstOrDefault(g => g.Id == id));
    }

    public Task<HarvestGrade?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Grades.FirstOrDefault(g => g.Id == id));
    }

    public Task<HarvestGrade?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        LastOriginalRowVersion = originalRowVersion;
        return Task.FromResult(Grades.FirstOrDefault(g => g.Id == id));
    }

    public Task<IReadOnlyList<HarvestGrade>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
    {
        IReadOnlyList<HarvestGrade> result = Grades.Where(g => ids.Contains(g.Id)).ToList();
        return Task.FromResult(result);
    }

    public Task<int> CountByOrchardAndVarietyAsync(Guid memberOrchardId, Guid varietyId, CancellationToken ct = default)
    {
        return Task.FromResult(Grades.Count(g => g.MemberOrchardId == memberOrchardId && g.VarietyId == varietyId));
    }

    public Task<IReadOnlyList<HarvestGrade>> GetByOrchardAndVarietyAsync(Guid memberOrchardId, Guid varietyId, CancellationToken ct = default)
    {
        IReadOnlyList<HarvestGrade> result = Grades
            .Where(g => g.MemberOrchardId == memberOrchardId && g.VarietyId == varietyId)
            .OrderBy(g => g.GradeOrder)
            .ToList();
        return Task.FromResult(result);
    }

    public Task<bool> ExistsByNameAsync(Guid memberOrchardId, Guid varietyId, string gradeName, Guid? excludeId = null, CancellationToken ct = default)
    {
        LastExistsByNameGradeName = gradeName;
        LastExistsByNameExcludeId = excludeId;
        var exists = Grades.Any(g =>
            g.MemberOrchardId == memberOrchardId &&
            g.VarietyId == varietyId &&
            (excludeId == null || g.Id != excludeId.Value) &&
            string.Equals(g.GradeName, gradeName, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(exists);
    }

    public Task<bool> IsUsedAsync(Guid gradeId, CancellationToken ct = default)
    {
        return Task.FromResult(UsedGradeIds.Contains(gradeId));
    }

    public Task AddAsync(HarvestGrade grade, CancellationToken ct = default)
    {
        Added.Add(grade);
        Grades.Add(grade);
        return Task.CompletedTask;
    }

    public void Remove(HarvestGrade grade)
    {
        Removed.Add(grade);
        Grades.Remove(grade);
    }
}

public sealed class FakeHarvestGradeQueries : IHarvestGradeQueries
{
    public List<HarvestGradeResponse> ListResult { get; set; } = [];
    public HarvestGradeResponse? DetailResult { get; set; }
    public int CallCount { get; private set; }
    public (Guid OrchardId, Guid VarietyId, HarvestGradeStatus? Status)? LastListArgs { get; private set; }
    public (Guid OrchardId, Guid VarietyId, Guid GradeId)? LastDetailArgs { get; private set; }

    public Task<IReadOnlyList<HarvestGradeResponse>> GetListAsync(
        Guid orchardId,
        Guid varietyId,
        HarvestGradeStatus? status,
        CancellationToken ct = default)
    {
        CallCount++;
        LastListArgs = (orchardId, varietyId, status);
        return Task.FromResult<IReadOnlyList<HarvestGradeResponse>>(ListResult);
    }

    public List<string> SuggestionResult { get; set; } = [];

    public Task<IReadOnlyList<string>> GetNameSuggestionsAsync(Guid varietyId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>(SuggestionResult);

    public Task<HarvestGradeResponse?> GetByIdAsync(
        Guid orchardId,
        Guid varietyId,
        Guid gradeId,
        CancellationToken ct = default)
    {
        CallCount++;
        LastDetailArgs = (orchardId, varietyId, gradeId);
        return Task.FromResult(DetailResult);
    }
}

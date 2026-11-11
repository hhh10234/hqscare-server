namespace HQSCare.Application.Common.Interfaces;

public interface IPasswordChangeRequirementQueries
{
    Task<bool?> GetRequirementAsync(Guid userId, CancellationToken ct = default);
}

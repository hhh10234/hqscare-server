namespace HQSCare.Infrastructure.Services;

public interface IExpiredInputCampaigns
{
    Task<IReadOnlyList<Guid>> GetBatchAsync(DateOnly today, CancellationToken ct);
}

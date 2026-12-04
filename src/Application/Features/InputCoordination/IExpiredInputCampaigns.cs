namespace HQSCare.Application.Features.InputCoordination;

public interface IExpiredInputCampaigns
{
    Task<IReadOnlyList<Guid>> GetBatchAsync(DateOnly today, CancellationToken ct);
}

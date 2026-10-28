using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IInputCampaignRepository
{
    Task<InputCampaign?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<InputCampaign?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(InputCampaign campaign, CancellationToken ct = default);
}

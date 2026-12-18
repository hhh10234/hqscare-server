using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SeasonProductionSummaries;

public interface ISeasonProductionSummaryPublisher
{
    Task<Result<SeasonProductionSummaryResponse>> PublishAsync(
        Guid cropSeasonId,
        Guid publisherUserId,
        CancellationToken ct = default);
}

using HQSCare.Application.Features.SeasonProductionSummaries.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SeasonProductionSummaries;

public interface ISeasonProductionSummaryPublisher
{
    Task<Result<SeasonProductionSummaryDto>> PublishAsync(
        Guid cropSeasonId,
        Guid publisherUserId,
        CancellationToken ct = default);
}

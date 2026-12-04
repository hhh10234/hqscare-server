using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputCoordination;

public interface IInputCoordinationExports
{
    Task<Result<CampaignExportDto>> ExportDemandSummaryAsync(Guid campaignId, CancellationToken ct);
}

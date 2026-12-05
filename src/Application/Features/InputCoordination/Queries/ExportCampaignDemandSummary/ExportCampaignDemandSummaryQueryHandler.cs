using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.ExportCampaignDemandSummary;

internal sealed class ExportCampaignDemandSummaryQueryHandler(IInputCoordinationExports exports)
    : IRequestHandler<ExportCampaignDemandSummaryQuery, Result<CampaignExportDto>>
{
    public async Task<Result<CampaignExportDto>> Handle(ExportCampaignDemandSummaryQuery request, CancellationToken ct) =>
        await exports.ExportDemandSummaryAsync(request.CampaignId, ct);
}

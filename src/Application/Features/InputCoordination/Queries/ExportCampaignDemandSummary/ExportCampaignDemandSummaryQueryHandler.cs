using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Queries.ExportCampaignDemandSummary;

internal sealed class ExportCampaignDemandSummaryQueryHandler(IInputCoordinationQueries exports)
    : IRequestHandler<ExportCampaignDemandSummaryQuery, Result<CampaignExportResponse>>
{
    public async Task<Result<CampaignExportResponse>> Handle(ExportCampaignDemandSummaryQuery request, CancellationToken ct) =>
        await exports.ExportDemandSummaryAsync(request.CampaignId, ct);
}

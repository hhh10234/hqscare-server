using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputCoordination.Queries.ExportCampaignDemandSummary;

public sealed record ExportCampaignDemandSummaryQuery(Guid CampaignId) : IQuery<Result<CampaignExportDto>>;

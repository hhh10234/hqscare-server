using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCampaignItems;

public sealed record GetCampaignItemsQuery(Guid CampaignId, InputCoordinationPage Page) : IQuery<Result<PaginatedList<CampaignItemDto>>>;

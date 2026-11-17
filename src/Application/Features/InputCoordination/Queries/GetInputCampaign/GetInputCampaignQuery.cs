using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputCampaign;

public sealed record GetInputCampaignQuery(Guid Id) : IQuery<Result<CampaignDetailDto>>;

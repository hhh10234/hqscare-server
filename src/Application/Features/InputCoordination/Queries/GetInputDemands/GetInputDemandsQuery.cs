using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputDemands;

public sealed record GetInputDemandsQuery(Guid CampaignId, int PageNumber = 1, int PageSize = 20, Guid? CampaignItemId = null, Guid? TargetOrchardId = null)
    : IQuery<Result<PaginatedList<InputDemandResponse>>>, IPaginatedQuery;

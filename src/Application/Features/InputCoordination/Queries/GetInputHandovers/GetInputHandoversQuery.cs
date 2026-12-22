using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandovers;

public sealed record GetInputHandoversQuery(
    int PageNumber = 1,
    int PageSize = 20,
    Guid? CampaignId = null,
    Guid? TargetOrchardId = null,
    HandoverStatus? HandoverStatus = null) : IQuery<Result<PaginatedList<InputHandoverResponse>>>, IPaginatedQuery;

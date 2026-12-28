using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecyclesPaged;

public sealed record GetVarietyLifecyclesPagedQuery(
    Guid? VarietyId,
    int PageNumber = 1,
    int PageSize = 20,
    ProtocolLifecycleStatus? Status = null,
    Guid? OrchardId = null) : IQuery<Result<PaginatedList<VarietyLifecycleSummaryResponse>>>, IPaginatedQuery;

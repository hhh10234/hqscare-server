using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetPendingProtocolExceptions;

public sealed record GetPendingProtocolExceptionsQuery(
    CarePlanAdjustmentApprovalStatus? ApprovalStatus = null,
    Guid? VarietyId = null,
    Guid? MemberOrchardId = null,
    int PageNumber = 1,
    int PageSize = 20) : IQuery<Result<PaginatedList<ProtocolExceptionItemResponse>>>, IPaginatedQuery;

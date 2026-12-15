using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetAvailableOrchards;

public sealed record GetAvailableOrchardsQuery(
    int PageNumber = 1,
    int PageSize = 10) : IQuery<Result<PaginatedList<MemberOrchardResponse>>>, IPaginatedQuery;

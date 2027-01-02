using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetOwnedOrchards;

public sealed record GetOwnedOrchardsQuery(
    int PageNumber = 1,
    int PageSize = 20,
    string? SearchTerm = null)
    : IQuery<Result<PaginatedList<OwnedOrchardResponse>>>, IPaginatedQuery;

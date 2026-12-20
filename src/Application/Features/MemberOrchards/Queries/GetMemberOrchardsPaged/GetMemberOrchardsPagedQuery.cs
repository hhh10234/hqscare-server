using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardsPaged;

public sealed record GetMemberOrchardsPagedQuery(
    int PageNumber = 1,
    int PageSize = 20,
    string? SearchTerm = null,
    OrchardStatus? Status = null) : IQuery<Result<PaginatedList<MemberOrchardDetailResponse>>>, IPaginatedQuery;

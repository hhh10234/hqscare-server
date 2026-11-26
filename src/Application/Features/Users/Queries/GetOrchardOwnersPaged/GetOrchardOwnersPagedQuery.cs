using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Users.Queries.GetOrchardOwnersPaged;

public sealed record GetOrchardOwnersPagedQuery(
    int PageNumber = 1,
    int PageSize = 10,
    bool AvailableOnly = false) : IQuery<Result<PaginatedList<OrchardOwnerDto>>>;

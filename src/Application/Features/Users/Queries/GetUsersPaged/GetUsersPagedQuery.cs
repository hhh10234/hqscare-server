using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Users.Queries.GetUsersPaged;

public sealed record GetUsersPagedQuery(
    int PageNumber = 1,
    int PageSize = 10,
    string? SearchTerm = null) : IQuery<Result<PaginatedList<UserDto>>>;

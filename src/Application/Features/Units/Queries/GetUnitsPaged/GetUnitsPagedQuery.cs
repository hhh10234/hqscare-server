using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Units.Queries.GetUnitsPaged;

public sealed record GetUnitsPagedQuery(
    int PageNumber = 1,
    int PageSize = 20,
    string? SearchTerm = null,
    MasterDataStatus? Status = null,
    Guid? InputProductId = null) : IQuery<Result<PaginatedList<UnitResponse>>>, IPaginatedQuery;

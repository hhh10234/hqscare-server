using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypeNameOptions;

public sealed record GetFruitTypeNameOptionsQuery(
    int PageNumber = 1,
    int PageSize = 20,
    string? SearchTerm = null,
    MasterDataStatus? Status = null) : IQuery<Result<PaginatedList<FruitTypeNameOptionResponse>>>, IPaginatedQuery;

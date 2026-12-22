using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Varieties.Queries.GetVarietyNameOptions;

public sealed record GetVarietyNameOptionsQuery(
    int PageNumber = 1,
    int PageSize = 20,
    string? SearchTerm = null,
    MasterDataStatus? Status = null,
    Guid? FruitTypeId = null) : IQuery<Result<PaginatedList<VarietyNameOptionResponse>>>, IPaginatedQuery;

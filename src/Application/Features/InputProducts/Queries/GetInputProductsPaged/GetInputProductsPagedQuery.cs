using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputProducts.Queries.GetInputProductsPaged;

public sealed record GetInputProductsPagedQuery(
    int PageNumber = 1,
    int PageSize = 20,
    string? SearchTerm = null,
    string? Category = null,
    MasterDataStatus? Status = null) : IQuery<Result<PaginatedList<InputProductResponse>>>, IPaginatedQuery;

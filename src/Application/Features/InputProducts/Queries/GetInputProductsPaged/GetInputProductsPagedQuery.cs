using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputProducts.Queries.GetInputProductsPaged;

public sealed record GetInputProductsPagedQuery(
    int PageNumber = 1,
    int PageSize = 20,
    string? SearchTerm = null,
    MasterDataStatus? Status = null,
    string? Category = null) : IQuery<Result<PaginatedList<InputProductDto>>>;

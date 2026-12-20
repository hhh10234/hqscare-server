using System.ComponentModel;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropCatalog.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CropCatalog.Queries.GetCropCatalogFruitTypes;

public sealed record GetCropCatalogFruitTypesQuery : IQuery<Result<PaginatedList<CropCatalogFruitTypeResponse>>>, IPaginatedQuery
{
    [DefaultValue(1)]
    public int PageNumber { get; init; } = 1;

    [DefaultValue(12)]
    public int PageSize { get; init; } = 12;

    public Guid? FruitTypeId { get; init; }
    public string? SearchTerm { get; init; }
    public MasterDataStatus? Status { get; init; }
    public CropCatalogFilterScope? FilterScope { get; init; }
}

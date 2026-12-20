using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropCatalog.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CropCatalog.Queries.GetCropCatalogVarieties;

public sealed record GetCropCatalogVarietiesQuery : IQuery<Result<CropCatalogVarietyPageResponse>>
{
    public Guid FruitTypeId { get; init; }

    [DefaultValue(20)]
    public int PageSize { get; init; } = 20;

    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Cursor { get; init; }

    public string? SearchTerm { get; init; }
    public MasterDataStatus? Status { get; init; }
    public CropCatalogFilterScope? FilterScope { get; init; }
}

using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CropCatalog.Contracts;

public sealed record CropCatalogFruitTypeResponse(
    Guid Id, string Name, MasterDataStatus Status, int VarietyCount, bool HasMatchingVarieties);

public sealed record CropCatalogVarietyResponse(Guid Id, Guid FruitTypeId, string Name, MasterDataStatus Status);

public sealed record CropCatalogVarietyPageMetadata(int PageSize, bool HasNextPage, string? NextCursor);

public sealed record CropCatalogVarietyPageResponse(
    IReadOnlyList<CropCatalogVarietyResponse> Items, CropCatalogVarietyPageMetadata Metadata);

namespace HQSCare.Application.Features.CropCatalog;

public interface ICropCatalogCursor
{
    string Encode(Guid fruitTypeId, CropCatalogFilter filter, CropCatalogPosition position);
    CropCatalogPosition? Decode(string token, Guid fruitTypeId, CropCatalogFilter filter);
}

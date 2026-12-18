using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropCatalog.Contracts;
using HQSCare.Application.Features.CropCatalog.Validation;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.CropCatalog.Queries.GetCropCatalogVarieties;

internal sealed class GetCropCatalogVarietiesQueryHandler(ICropCatalogQueries queries, ICropCatalogCursor cursor)
    : IRequestHandler<GetCropCatalogVarietiesQuery, Result<CropCatalogVarietyPageResponse>>
{
    public async Task<Result<CropCatalogVarietyPageResponse>> Handle(
        GetCropCatalogVarietiesQuery request, CancellationToken cancellationToken)
    {
        var filter = CropCatalogFilter.Create(request.SearchTerm, request.Status, request.FilterScope);
        CropCatalogPosition? after = null;
        if (request.Cursor is not null)
        {
            after = cursor.Decode(request.Cursor, request.FruitTypeId, filter);
            if (after is null)
            {
                return Result.Failure<CropCatalogVarietyPageResponse>(ValidationError.FromItems([
                    new ValidationErrorItem("cursor", CropCatalogValidationCodes.CursorInvalidValue,
                        "Cursor is invalid, expired, or belongs to a different catalog query.")
                ]));
            }
        }

        var rows = await queries.GetVarietiesAsync(
            request.FruitTypeId, filter, after, request.PageSize + 1, cancellationToken);

        if (rows.Count <= request.PageSize)
        {
            return Result.Success(new CropCatalogVarietyPageResponse(
                rows, new CropCatalogVarietyPageMetadata(request.PageSize, false, null)));
        }

        var items = rows.Take(request.PageSize).ToArray();
        var last = items[^1];
        var nextCursor = cursor.Encode(request.FruitTypeId, filter, new CropCatalogPosition(last.Name, last.Id));
        return Result.Success(new CropCatalogVarietyPageResponse(
            items, new CropCatalogVarietyPageMetadata(request.PageSize, true, nextCursor)));
    }
}

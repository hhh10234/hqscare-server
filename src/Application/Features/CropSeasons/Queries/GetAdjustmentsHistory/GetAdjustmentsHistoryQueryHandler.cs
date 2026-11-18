using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetAdjustmentsHistory;

internal sealed class GetAdjustmentsHistoryQueryHandler(
    ISeasonalCarePlanQueries queries,
    ICurrentUser currentUser)
    : IRequestHandler<GetAdjustmentsHistoryQuery, Result<PagedAdjustmentsDto>>
{
    public async Task<Result<PagedAdjustmentsDto>> Handle(
        GetAdjustmentsHistoryQuery request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (request.CropSeasonId == Guid.Empty)
        {
            return Result.Failure<PagedAdjustmentsDto>(ValidationError.FromItems([
                new ValidationErrorItem(
                    "cropSeasonId",
                    CropSeasonValidationCodes.IdRequired,
                    "Crop season identifier is required.")
            ]));
        }

        if (request.Limit < 1 || request.Limit > ISeasonalCarePlanQueries.MaxHistoryLimit)
        {
            return Result.Failure<PagedAdjustmentsDto>(ValidationError.FromItems([
                new ValidationErrorItem(
                    "limit",
                    AdjustCarePlanValidationCodes.LimitOutOfRange,
                    "History page limit must be between 1 and 50.")
            ]));
        }

        AdjustmentHistoryCursor? decodedCursor = null;
        if (request.Cursor is not null && !AdjustmentHistoryCursor.TryDecode(request.Cursor, out decodedCursor))
        {
            return Result.Failure<PagedAdjustmentsDto>(ValidationError.FromItems([
                new ValidationErrorItem(
                    "cursor",
                    AdjustCarePlanValidationCodes.CursorInvalidFormat,
                    "Pagination cursor format is invalid.")
            ]));
        }

        var result = await queries.GetAdjustmentsHistoryAsync(
            request.CropSeasonId,
            currentUser.Id,
            request.Limit,
            decodedCursor,
            cancellationToken);

        if (result.IsFailure)
        {
            return result;
        }

        var page = result.Value;
        if (!page.HasMore)
        {
            return Result.Success(page with { NextCursor = null });
        }

        if (string.IsNullOrWhiteSpace(page.NextCursor) && page.Items.Count > 0)
        {
            var lastItem = page.Items[^1];
            return Result.Success(page with
            {
                NextCursor = AdjustmentHistoryCursor.Encode(lastItem.EffectiveDate, lastItem.AdjustmentId)
            });
        }

        return Result.Success(page);
    }
}


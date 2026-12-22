using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;
using MediatR;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetAdjustmentsHistory;

internal sealed class GetAdjustmentsHistoryQueryHandler(
    ICropSeasonQueries queries,
    ICurrentUser currentUser)
    : IRequestHandler<GetAdjustmentsHistoryQuery, Result<PagedAdjustmentsResponse>>
{
    public async Task<Result<PagedAdjustmentsResponse>> Handle(
        GetAdjustmentsHistoryQuery request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (request.CropSeasonId == Guid.Empty)
        {
            return Result.Failure<PagedAdjustmentsResponse>(ValidationError.FromItems([
                new ValidationErrorItem(
                    "cropSeasonId",
                    CropSeasonValidationCodes.IdRequired,
                    "Crop season identifier is required.")
            ]));
        }

        if (request.Limit < 1 || request.Limit > ICropSeasonQueries.MaxHistoryLimit)
        {
            return Result.Failure<PagedAdjustmentsResponse>(ValidationError.FromItems([
                new ValidationErrorItem(
                    "limit",
                    AdjustCarePlanValidationCodes.LimitOutOfRange,
                    "History page limit must be between 1 and 50.")
            ]));
        }

        AdjustmentHistoryCursor? decodedCursor = null;
        if (request.Cursor is not null && !AdjustmentHistoryCursor.TryDecode(request.Cursor, out decodedCursor))
        {
            return Result.Failure<PagedAdjustmentsResponse>(ValidationError.FromItems([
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

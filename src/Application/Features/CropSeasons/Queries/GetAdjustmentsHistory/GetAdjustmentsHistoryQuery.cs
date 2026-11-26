using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetAdjustmentsHistory;

public sealed record GetAdjustmentsHistoryQuery(
    Guid CropSeasonId,
    int Limit = ISeasonalCarePlanQueries.DefaultHistoryLimit,
    string? Cursor = null) : IQuery<Result<PagedAdjustmentsDto>>;


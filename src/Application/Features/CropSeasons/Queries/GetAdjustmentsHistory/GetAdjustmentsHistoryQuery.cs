using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Queries.GetAdjustmentsHistory;

public sealed record GetAdjustmentsHistoryQuery(
    Guid CropSeasonId,
    int Limit = ICropSeasonQueries.DefaultHistoryLimit,
    string? Cursor = null) : IQuery<Result<PagedAdjustmentsResponse>>;

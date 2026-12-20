using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.ApplySeasonalCarePlan;

public sealed record ApplySeasonalCarePlanCommand(
    Guid CropSeasonId,
    string? RowVersion,
    IReadOnlyDictionary<Guid, DateOnly>? OneTimeDates = null,
    IReadOnlyDictionary<Guid, DateOnly>? ExpectedReviewDates = null) : ICommand<Result<ApplySeasonalCarePlanResponse>>;

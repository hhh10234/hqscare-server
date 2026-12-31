using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;

public sealed record CreateCropSeasonCommand(
    Guid? MemberOrchardId,
    Guid? ZoneId,
    Guid? VarietyId,
    Guid? CurrentLifecycleStageId,
    Guid? BaselineLifecycleId,
    Guid? InitialSeasonalStageId,
    string? SeasonName,
    DateOnly? StartDate,
    DateOnly? EndDate = null,
    IReadOnlyDictionary<Guid, DateOnly>? OneTimeDates = null,
    IReadOnlyDictionary<Guid, DateOnly>? ExpectedReviewDates = null,
    decimal? ExpectedYieldKg = null,
    DateOnly? ExpectedHarvestFrom = null,
    DateOnly? ExpectedHarvestTo = null,
    Guid? RequestId = null,
    Guid? RecipientId = null) : ICommand<Result<CreateCropSeasonResponse>>;

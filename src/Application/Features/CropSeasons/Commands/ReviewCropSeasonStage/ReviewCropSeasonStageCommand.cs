using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.ReviewCropSeasonStage;

public sealed record ReviewCropSeasonStageCommand(
    Guid Id,
    Guid StageId,
    DateOnly? ReviewDate,
    string? FieldObservations,
    string? Decision,
    string? Reason,
    DateOnly? NextReviewDate,
    IReadOnlyDictionary<Guid, DateOnly>? NextStageOneTimeDates,
    string? RowVersion) : ICommand<Result<ReviewStageResponse>>;

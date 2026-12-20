using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.AdjustCarePlan;

public sealed record AdjustCarePlanCommand(
    Guid CropSeasonId,
    Guid CareActionId,
    string? AdjustedRule,
    string? Reason,
    DateOnly? EffectiveDate,
    int? NewCycleIntervalDays,
    DateOnly? NewOneTimeDate,
    string? RowVersion) : ICommand<Result<AdjustCarePlanResponse>>, IPhiSeasonMutationCommand;

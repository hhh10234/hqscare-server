using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.CloseCropSeason;

public sealed record CloseCropSeasonCommand(
    Guid CropSeasonId,
    DateOnly EndDate,
    string RowVersion) : ICommand<Result<Guid>>;

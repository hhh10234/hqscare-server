using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.RenameCropSeason;

public sealed record RenameCropSeasonCommand(Guid Id, string? SeasonName, string? RowVersion) : ICommand<Result>;

using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.CancelCropSeason;

public sealed record CancelCropSeasonCommand(Guid Id, string Reason, string RowVersion) : ICommand<Result>;

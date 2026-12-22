using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.UpdateCropSeason;

public sealed record UpdateCropSeasonCommand(Guid Id, UpdateCropSeasonRequest Request) : ICommand<Result>;

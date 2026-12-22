using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.SeasonProductionSummaries.Commands.PublishSeasonProductionSummary;

public sealed record PublishSeasonProductionSummaryCommand(Guid CropSeasonId)
    : ICommand<Result<SeasonProductionSummaryResponse>>, IPublicationCommand;

using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.SeasonProductionSummaries.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.SeasonProductionSummaries.Commands.PublishSeasonProductionSummary;

internal sealed class PublishSeasonProductionSummaryCommandHandler(
    ISeasonProductionSummaryPublisher summaryPublisher,
    ICurrentUser currentUser)
    : IRequestHandler<PublishSeasonProductionSummaryCommand, Result<SeasonProductionSummaryDto>>
{
    public async Task<Result<SeasonProductionSummaryDto>> Handle(
        PublishSeasonProductionSummaryCommand request, CancellationToken cancellationToken)
    {
        return await summaryPublisher.PublishAsync(request.CropSeasonId, currentUser.Id, cancellationToken);
    }
}

using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.SeasonProductionSummaries.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.SeasonProductionSummaries.Commands.PublishSeasonProductionSummary;

internal sealed class PublishSeasonProductionSummaryCommandHandler(
    ISeasonProductionSummaryPublisher summaryPublisher,
    ICurrentUser currentUser)
    : IRequestHandler<PublishSeasonProductionSummaryCommand, Result<SeasonProductionSummaryResponse>>
{
    public async Task<Result<SeasonProductionSummaryResponse>> Handle(
        PublishSeasonProductionSummaryCommand request, CancellationToken cancellationToken)
    {
        return await summaryPublisher.PublishAsync(request.CropSeasonId, currentUser.Id, cancellationToken);
    }
}

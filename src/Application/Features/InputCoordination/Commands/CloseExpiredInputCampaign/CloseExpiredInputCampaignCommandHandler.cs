using HQSCare.Application.Common.Time;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.InputCoordination.Commands.CloseExpiredInputCampaign;

internal sealed class CloseExpiredInputCampaignCommandHandler(IInputCoordinationRepository campaigns,
    IChangeHistoryRepository history, TimeProvider clock)
    : IRequestHandler<CloseExpiredInputCampaignCommand, Result>
{
    public async Task<Result> Handle(CloseExpiredInputCampaignCommand request, CancellationToken ct)
    {
        var campaign = await campaigns.GetCampaignAsync(request.Id, ct);
        var today = clock.GetVietnamToday();
        if (campaign is null || campaign.Status != InputCampaignStatus.Open || campaign.RegistrationDeadline >= today)
        {
            return Result.Success();
        }

        var result = campaign.CloseRegistration(today);
        if (result.IsFailure)
        {
            return result;
        }

        await history.AddAsync(ChangeHistory.Create(nameof(InputCampaign), campaign.Id, "Update", nameof(InputCampaign.Status),
            "{\"Status\":\"Open\"}", "{\"Status\":\"RegistrationClosed\"}", "Registration deadline passed.",
            null, ActorType.BackgroundJob, clock.GetUtcNow()), ct);
        return Result.Success();
    }
}

using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.InputCoordination.Commands.CloseExpiredInputCampaign;

public sealed record CloseExpiredInputCampaignCommand(Guid Id) : ICommand<Result>, IInputCoordinationCommand
{
    public Guid? CampaignId => Id;
    public Guid? HandoverId => null;
}

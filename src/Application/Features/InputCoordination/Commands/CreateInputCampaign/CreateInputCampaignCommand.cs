using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateInputCampaign;

public sealed record CreateInputCampaignCommand(CreateCampaignInput Body) : ICommand<Result<CoordinationResourceResponse>>;

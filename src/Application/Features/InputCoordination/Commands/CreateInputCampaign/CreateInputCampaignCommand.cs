using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateInputCampaign;

public sealed record CreateInputCampaignCommand(CreateCampaignInput Body) : ICommand<Result<CoordinationResourceDto>>;

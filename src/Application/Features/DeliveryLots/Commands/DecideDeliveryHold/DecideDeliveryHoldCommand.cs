using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.DeliveryLots.Commands.DecideDeliveryHold;

public sealed record DecideDeliveryHoldCommand(Guid CropSeasonId, DeliveryHoldRequest Decision)
    : ICommand<Result<DeliveryHoldResponse>>;

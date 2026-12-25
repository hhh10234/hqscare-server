using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.BuyerShipments.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.BuyerShipments.Commands.RecordBuyerReturn;

// UC-096: records goods the buyer returned from one shipment.
public sealed record RecordBuyerReturnCommand(Guid OutputContractId, Guid ShipmentId, DateOnly? ReturnDate, BuyerReturnReason? ReasonGroup,
    string? Note, IReadOnlyList<ReturnLineBody> Lines)
    : ICommand<Result<ShipmentMutationResponse>>, IContractMutationCommand;

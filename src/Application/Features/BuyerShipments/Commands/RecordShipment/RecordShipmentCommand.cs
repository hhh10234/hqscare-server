using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.BuyerShipments.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.BuyerShipments.Commands.RecordShipment;

// UC-095: records goods handed to the buyer, lot by lot.
public sealed record RecordShipmentCommand(Guid OutputContractId, string ShipmentCode, DateOnly? ShipmentDate, string? Note,
    IReadOnlyList<ShipmentLineBody> Lines, bool ConfirmAboveTolerance, IReadOnlyList<Guid> UploadIds,
    IReadOnlyDictionary<string, string> UploadRowVersions)
    : ICommand<Result<ShipmentMutationResponse>>, IContractMutationCommand;

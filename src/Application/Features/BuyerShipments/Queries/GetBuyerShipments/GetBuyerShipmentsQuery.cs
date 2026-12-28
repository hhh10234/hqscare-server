using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.BuyerShipments.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.BuyerShipments.Queries.GetBuyerShipments;

// UC-095, UC-096: shipments of a contract, newest first, with lines, returns and documents.
public sealed record GetBuyerShipmentsQuery(Guid OutputContractId) : IQuery<Result<IReadOnlyList<BuyerShipmentResponse>>>;

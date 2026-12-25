using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.BuyerShipments.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.BuyerShipments.Queries.GetShipmentProposal;

// UC-095 step 2, GBR-145: the lots that can be shipped and the proposed quantities.
public sealed record GetShipmentProposalQuery(Guid OutputContractId) : IQuery<Result<ShipmentProposalResponse>>;

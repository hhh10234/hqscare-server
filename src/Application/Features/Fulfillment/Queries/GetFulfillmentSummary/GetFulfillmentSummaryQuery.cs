using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Fulfillment.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Fulfillment.Queries.GetFulfillmentSummary;

public sealed record GetFulfillmentSummaryQuery(Guid ContractId, Guid? ItemId = null) : IQuery<Result<FulfillmentSummaryResponse>>;

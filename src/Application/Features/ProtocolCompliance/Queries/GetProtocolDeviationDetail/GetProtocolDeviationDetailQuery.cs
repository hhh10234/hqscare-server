using HQSCare.Application.Features.ProtocolCompliance.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.ProtocolCompliance.Queries.GetProtocolDeviationDetail;

public sealed record GetProtocolDeviationDetailQuery(Guid AdjustmentId)
    : IRequest<Result<ProtocolDeviationSummaryItemResponse>>;

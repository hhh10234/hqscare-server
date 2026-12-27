using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetProtocolWriteMode;

public sealed record GetProtocolWriteModeQuery(Guid VarietyId) : IQuery<Result<ProtocolWriteModeResponse>>;

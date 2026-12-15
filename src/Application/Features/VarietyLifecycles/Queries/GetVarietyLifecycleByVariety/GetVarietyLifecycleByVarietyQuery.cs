using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleByVariety;

public sealed record GetVarietyLifecycleByVarietyQuery(Guid VarietyId, Guid? OrchardId = null) : IQuery<Result<VarietyLifecycleDetailResponse>>;

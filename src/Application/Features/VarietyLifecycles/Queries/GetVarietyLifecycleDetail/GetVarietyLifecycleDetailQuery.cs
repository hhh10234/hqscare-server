using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleDetail;

public sealed record GetVarietyLifecycleDetailQuery(Guid Id, Guid? OrchardId = null) : IQuery<Result<VarietyLifecycleDetailResponse>>;

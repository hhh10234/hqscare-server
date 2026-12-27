using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleVersions;

public sealed record GetVarietyLifecycleVersionsQuery(Guid Id, Guid? OrchardId = null) : IQuery<Result<IReadOnlyList<VarietyLifecycleVersionResponse>>>;

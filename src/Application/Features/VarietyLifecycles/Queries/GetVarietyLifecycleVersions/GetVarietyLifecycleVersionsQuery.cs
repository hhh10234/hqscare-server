using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleVersions;

public sealed record GetVarietyLifecycleVersionsQuery(Guid Id) : IQuery<Result<IReadOnlyList<VarietyLifecycleVersionResponse>>>;

using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardLayoutVersionById;

public sealed record GetOrchardLayoutVersionByIdQuery(
    Guid OrchardId,
    Guid VersionId) : IQuery<Result<OrchardLayoutVersionDetailResponse>>;

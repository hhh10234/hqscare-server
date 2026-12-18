using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetOwnerRejoinTaskRowVersion;

public sealed record GetOwnerRejoinTaskRowVersionQuery(Guid TaskId) : IQuery<Result<string>>;

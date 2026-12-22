using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerInvitation;

public sealed record GetWorkerInvitationQuery(Guid TaskId) : IQuery<Result<WorkerInvitationResponse>>;

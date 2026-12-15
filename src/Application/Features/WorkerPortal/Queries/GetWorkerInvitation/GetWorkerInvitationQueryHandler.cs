using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerInvitation;

internal sealed class GetWorkerInvitationQueryHandler(
    ICareTaskRepository careTaskRepository,
    IOrchardQueries orchardQueries,
    IWorkerSecurityRepository securityRepository,
    IWorkerInvitationProtector invitationProtector,
    ICurrentUser currentUser)
    : IRequestHandler<GetWorkerInvitationQuery, Result<WorkerInvitationResponse>>
{
    public async Task<Result<WorkerInvitationResponse>> Handle(
        GetWorkerInvitationQuery request,
        CancellationToken cancellationToken)
    {
        if (request.TaskId == Guid.Empty)
        {
            return Result.Failure<WorkerInvitationResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        var task = await careTaskRepository.GetByIdAsync(request.TaskId, cancellationToken);
        if (task is null)
        {
            return Result.Failure<WorkerInvitationResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (!await orchardQueries.OrchardBelongsToOwnerAsync(task.MemberOrchardId, currentUser.Id, cancellationToken))
        {
            return Result.Failure<WorkerInvitationResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (!task.IsInvitationActive
            || string.IsNullOrWhiteSpace(task.InvitationProtectedToken)
            || task.ExecutionMethod != CareTaskExecutionMethod.Worker
            || task.Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure<WorkerInvitationResponse>(WorkerPortalErrors.InvitationNotFound);
        }

        var root = await securityRepository.GetSecurityRootAsync(cancellationToken);
        var state = await securityRepository.GetTaskSecurityStateAsync(task.Id, cancellationToken);

        if (state is null
            || state.IsClosed
            || !string.Equals(state.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal))
        {
            return Result.Failure<WorkerInvitationResponse>(WorkerPortalErrors.InvitationNotFound);
        }

        var rawToken = invitationProtector.UnprotectToken(
            task.Id,
            state.InvitationGeneration,
            task.InvitationProtectedToken);

        if (rawToken is null)
        {
            return Result.Failure<WorkerInvitationResponse>(WorkerPortalErrors.SecurityStateUnavailable);
        }

        return Result.Success(new WorkerInvitationResponse(
            task.Id,
            invitationProtector.BuildInvitationUrl(rawToken),
            state.InvitationGeneration,
            invitationActive: true,
            RowVersionHelper.ToBase64(task.RowVersion)));
    }
}

using HQSCare.Application.Features.WorkerPortal;

namespace HQSCare.Infrastructure.Persistence.Services;

/// <summary>
/// Transactional SQL coordinators for completion projection publication, two-phase cleanup,
/// chunked staging, and CommitUnknown outcome reconciliation.
/// </summary>
internal sealed partial class WorkerCompletionProjectionCoordinators(
    ApplicationDbContext context,
    WorkerPortalLockCoordinator lockCoordinator,
    TimeProvider timeProvider)
    : IWorkerCompletionPublicationCoordinator,
      IWorkerCompletionCleanupCoordinator,
      IWorkerCompletionStagingCoordinator
{

}

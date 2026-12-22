using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal;

public interface IWorkerCompletionPublicationCoordinator
{
    Task<Result> PublishValidatedCandidateAsync(
        Guid taskId,
        Guid datasetId,
        byte[] expectedTaskRowVersion,
        long expectedCompletionRevision,
        string expectedManifestDigest,
        CancellationToken ct = default);

    Task<Result<PublicationResolutionOutcome>> ResolvePublicationCommitUnknownAsync(
        Guid taskId,
        Guid datasetId,
        CancellationToken ct = default);
}

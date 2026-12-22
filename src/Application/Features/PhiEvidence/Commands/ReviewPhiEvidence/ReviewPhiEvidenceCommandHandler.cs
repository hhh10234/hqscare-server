using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.PhiEvidence.Commands.ReviewPhiEvidence;

internal sealed class ReviewPhiEvidenceCommandHandler(
    IPhiEvidenceRepository repository,
    IPhiEvidenceQueries queries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ReviewPhiEvidenceCommand, Result<PhiEvidenceMutationResponse>>
{
    public async Task<Result<PhiEvidenceMutationResponse>> Handle(ReviewPhiEvidenceCommand request, CancellationToken ct)
    {
        var scope = currentUser.IsInRole(Roles.CooperativeRepresentative)
            ? await queries.FindScopeAsync(request.CropSeasonId, ownerId: null, ct)
            : null;
        if (scope is null)
        {
            return Result.Failure<PhiEvidenceMutationResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        await queries.LockRegionAsync(scope.ZoneId, ct);
        var evidence = await repository.GetTrackedAsync(scope.CropSeasonId, request.EvidenceId, ct);
        if (evidence is null || evidence.ZoneId != scope.ZoneId)
        {
            return Result.Failure<PhiEvidenceMutationResponse>(PhiEvidenceErrors.NotFound(request.EvidenceId));
        }

        if (evidence.CurrentVersion != request.Version || evidence.CurrentStatus != PhiEvidenceStatus.Pending)
        {
            return Result.Failure<PhiEvidenceMutationResponse>(CommonErrors.ConcurrencyConflict);
        }

        var revision = await repository.GetRevisionForReviewAsync(evidence.Id, request.Version, ct);
        if (revision is null)
        {
            return Result.Failure<PhiEvidenceMutationResponse>(PhiEvidenceErrors.NotFound(request.EvidenceId));
        }

        var result = evidence.Review(revision, request.Verified!.Value, request.Reason!.Trim(), currentUser.Id, timeProvider.GetUtcNow());
        return result.IsSuccess
            ? Result.Success(new PhiEvidenceMutationResponse(evidence, revision))
            : Result.Failure<PhiEvidenceMutationResponse>(result.Error);
    }
}

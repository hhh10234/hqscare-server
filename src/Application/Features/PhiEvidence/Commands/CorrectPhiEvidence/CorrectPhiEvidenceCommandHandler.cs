using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.PhiEvidence.Common;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.PhiEvidence.Commands.CorrectPhiEvidence;

internal sealed class CorrectPhiEvidenceCommandHandler(
    IPhiEvidenceRepository repository,
    IPhiEvidenceQueries queries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<CorrectPhiEvidenceCommand, Result<PhiEvidenceMutationResponse>>
{
    public async Task<Result<PhiEvidenceMutationResponse>> Handle(CorrectPhiEvidenceCommand request, CancellationToken ct)
    {
        var scope = await PhiEvidenceScopeHelper.FindOwnerScopeAsync(queries, currentUser, request.CropSeasonId, ct);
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

        if (!evidence.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure<PhiEvidenceMutationResponse>(CommonErrors.ConcurrencyConflict);
        }

        var validated = await PhiEvidenceScopeHelper.ValidateAsync(queries, timeProvider, scope, evidence, request.Content!, ct);
        if (validated.IsFailure)
        {
            return Result.Failure<PhiEvidenceMutationResponse>(validated.Error);
        }

        var revision = evidence.Submit(request.Content!.ToDomain(), currentUser.Id, timeProvider.GetUtcNow());
        await repository.AddRevisionAsync(revision, ct);
        return Result.Success(new PhiEvidenceMutationResponse(evidence, revision));
    }
}

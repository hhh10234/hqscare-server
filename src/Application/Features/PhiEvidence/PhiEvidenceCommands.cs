using FluentValidation;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.PhiEvidence;

public sealed record SubmitPhiEvidenceCommand(
    Guid CropSeasonId,
    PhiEvidenceKind Kind,
    Guid? DeliveryLotId,
    Guid? InputProductId,
    Guid? TaskResourceId,
    PhiEvidenceInput? Content)
    : ICommand<Result<PhiEvidenceMutationDto>>, IPhiSeasonMutationCommand;

public sealed record CorrectPhiEvidenceCommand(
    Guid CropSeasonId,
    Guid EvidenceId,
    byte[]? RowVersion,
    PhiEvidenceInput? Content)
    : ICommand<Result<PhiEvidenceMutationDto>>, IPhiSeasonMutationCommand;

public sealed record ReviewPhiEvidenceCommand(
    Guid CropSeasonId,
    Guid EvidenceId,
    int Version,
    bool? Verified,
    string? Reason)
    : ICommand<Result<PhiEvidenceMutationDto>>, IPublicationCommand;

internal sealed class SubmitPhiEvidenceCommandValidator : AbstractValidator<SubmitPhiEvidenceCommand>
{
    public SubmitPhiEvidenceCommandValidator()
    {
        RuleFor(x => x.CropSeasonId).NotEmpty().WithErrorCode(CommonValidationCodes.CropSeasonIdInvalid);
        RuleFor(x => x.Kind).IsInEnum().WithErrorCode(PhiEvidenceValidationCodes.ContentInvalid);
        RuleFor(x => x.Content).Must(PhiEvidenceContentRules.HasRequiredFields).WithErrorCode(PhiEvidenceValidationCodes.ContentInvalid);
    }
}

internal sealed class CorrectPhiEvidenceCommandValidator : AbstractValidator<CorrectPhiEvidenceCommand>
{
    public CorrectPhiEvidenceCommandValidator()
    {
        RuleFor(x => x.CropSeasonId).NotEmpty().WithErrorCode(CommonValidationCodes.CropSeasonIdInvalid);
        RuleFor(x => x.EvidenceId).NotEmpty().WithErrorCode(PhiEvidenceValidationCodes.IdRequired);
        RuleFor(x => x.RowVersion).Must(version => version is { Length: 8 }).WithErrorCode(PhiEvidenceValidationCodes.RowVersionInvalid);
        RuleFor(x => x.Content).Must(PhiEvidenceContentRules.HasRequiredFields).WithErrorCode(PhiEvidenceValidationCodes.ContentInvalid);
    }
}

internal sealed class ReviewPhiEvidenceCommandValidator : AbstractValidator<ReviewPhiEvidenceCommand>
{
    public ReviewPhiEvidenceCommandValidator()
    {
        RuleFor(x => x.CropSeasonId).NotEmpty().WithErrorCode(CommonValidationCodes.CropSeasonIdInvalid);
        RuleFor(x => x.EvidenceId).NotEmpty().WithErrorCode(PhiEvidenceValidationCodes.IdRequired);
        RuleFor(x => x.Version).GreaterThan(0).WithErrorCode(PhiEvidenceValidationCodes.ReviewInvalid);
        RuleFor(x => x.Verified).NotNull().WithErrorCode(PhiEvidenceValidationCodes.ReviewInvalid);
        RuleFor(x => x.Reason)
            .Must(reason => PhiEvidenceContentRules.HasText(reason, PhiEvidenceRevision.MaxReasonLength))
            .WithErrorCode(PhiEvidenceValidationCodes.ContentInvalid);
    }
}

internal sealed class PhiEvidenceCommandHandler(
    IPhiEvidenceRepository repository,
    IPhiEvidenceQueries queries,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<SubmitPhiEvidenceCommand, Result<PhiEvidenceMutationDto>>,
      IRequestHandler<CorrectPhiEvidenceCommand, Result<PhiEvidenceMutationDto>>,
      IRequestHandler<ReviewPhiEvidenceCommand, Result<PhiEvidenceMutationDto>>
{
    public async Task<Result<PhiEvidenceMutationDto>> Handle(SubmitPhiEvidenceCommand request, CancellationToken ct)
    {
        var scope = await FindOwnerScopeAsync(request.CropSeasonId, ct);
        if (scope is null)
        {
            return Result.Failure<PhiEvidenceMutationDto>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        await queries.LockRegionAsync(scope.ZoneId, ct);
        var evidence = PhiEvidenceDocument.Create(scope.CropSeasonId, scope.ZoneId, scope.VarietyId,
            request.Kind, request.DeliveryLotId, request.InputProductId, request.TaskResourceId);
        var validated = await ValidateAsync(scope, evidence, request.Content!, ct);
        if (validated.IsFailure)
        {
            return Result.Failure<PhiEvidenceMutationDto>(validated.Error);
        }

        if (request.TaskResourceId is { } resourceId
            && await queries.HasResourceEvidenceAsync(scope.ZoneId, resourceId, request.Kind, ct))
        {
            return Result.Failure<PhiEvidenceMutationDto>(PhiEvidenceErrors.ApplicationAlreadyRecorded);
        }

        var revision = evidence.Submit(request.Content!.ToDomain(), currentUser.Id, timeProvider.GetUtcNow());
        await repository.AddDocumentAsync(evidence, ct);
        await repository.AddRevisionAsync(revision, ct);
        return Result.Success(new PhiEvidenceMutationDto(evidence, revision));
    }

    public async Task<Result<PhiEvidenceMutationDto>> Handle(CorrectPhiEvidenceCommand request, CancellationToken ct)
    {
        var scope = await FindOwnerScopeAsync(request.CropSeasonId, ct);
        if (scope is null)
        {
            return Result.Failure<PhiEvidenceMutationDto>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        await queries.LockRegionAsync(scope.ZoneId, ct);
        var evidence = await repository.GetTrackedAsync(scope.CropSeasonId, request.EvidenceId, ct);
        if (evidence is null || evidence.ZoneId != scope.ZoneId)
        {
            return Result.Failure<PhiEvidenceMutationDto>(PhiEvidenceErrors.NotFound(request.EvidenceId));
        }

        if (!evidence.RowVersion.AsSpan().SequenceEqual(request.RowVersion))
        {
            return Result.Failure<PhiEvidenceMutationDto>(CommonErrors.ConcurrencyConflict);
        }

        var validated = await ValidateAsync(scope, evidence, request.Content!, ct);
        if (validated.IsFailure)
        {
            return Result.Failure<PhiEvidenceMutationDto>(validated.Error);
        }

        var revision = evidence.Submit(request.Content!.ToDomain(), currentUser.Id, timeProvider.GetUtcNow());
        await repository.AddRevisionAsync(revision, ct);
        return Result.Success(new PhiEvidenceMutationDto(evidence, revision));
    }

    public async Task<Result<PhiEvidenceMutationDto>> Handle(ReviewPhiEvidenceCommand request, CancellationToken ct)
    {
        var scope = currentUser.IsInRole(Roles.CooperativeRepresentative)
            ? await queries.FindScopeAsync(request.CropSeasonId, ownerId: null, ct)
            : null;
        if (scope is null)
        {
            return Result.Failure<PhiEvidenceMutationDto>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        await queries.LockRegionAsync(scope.ZoneId, ct);
        var evidence = await repository.GetTrackedAsync(scope.CropSeasonId, request.EvidenceId, ct);
        if (evidence is null || evidence.ZoneId != scope.ZoneId)
        {
            return Result.Failure<PhiEvidenceMutationDto>(PhiEvidenceErrors.NotFound(request.EvidenceId));
        }

        if (evidence.CurrentVersion != request.Version || evidence.CurrentStatus != PhiEvidenceStatus.Pending)
        {
            return Result.Failure<PhiEvidenceMutationDto>(CommonErrors.ConcurrencyConflict);
        }

        var revision = await repository.GetRevisionForReviewAsync(evidence.Id, request.Version, ct);
        if (revision is null)
        {
            return Result.Failure<PhiEvidenceMutationDto>(PhiEvidenceErrors.NotFound(request.EvidenceId));
        }

        var result = evidence.Review(revision, request.Verified!.Value, request.Reason!.Trim(), currentUser.Id, timeProvider.GetUtcNow());
        return result.IsSuccess
            ? Result.Success(new PhiEvidenceMutationDto(evidence, revision))
            : Result.Failure<PhiEvidenceMutationDto>(result.Error);
    }

    private Task<PhiEvidenceScope?> FindOwnerScopeAsync(Guid cropSeasonId, CancellationToken ct) =>
        currentUser.IsInRole(Roles.OrchardOwner)
            ? queries.FindScopeAsync(cropSeasonId, currentUser.Id, ct)
            : Task.FromResult<PhiEvidenceScope?>(null);

    private async Task<Result> ValidateAsync(PhiEvidenceScope scope, PhiEvidenceDocument evidence, PhiEvidenceInput input, CancellationToken ct)
    {
        var today = timeProvider.GetVietnamToday();
        if (!PhiEvidenceContentRules.MatchesKind(evidence, input, scope.StartDate, today))
        {
            return Result.Failure(PhiEvidenceErrors.InvalidContent);
        }

        if (evidence.DeliveryLotId is { } lotId
            && !await queries.CanSubstituteLotHarvestAsync(scope, lotId, input.Date!.Value, ct))
        {
            return Result.Failure(PhiEvidenceErrors.InvalidContent);
        }

        if (evidence.InputProductId is { } productId)
        {
            if (!await queries.HasProductAsync(productId, ct)
                || (input.LabelEvidenceRevisionId is { } labelId && !await queries.MatchesLabelRevisionAsync(scope, labelId, productId, ct)))
            {
                return Result.Failure(PhiEvidenceErrors.InvalidContent);
            }
        }

        if (evidence.TaskResourceId is { } resourceId)
        {
            var declaresNonPesticide = evidence.Kind == PhiEvidenceKind.NonPesticideMaterial;
            if (!await queries.MatchesResourceAsync(scope, resourceId, evidence.InputProductId, declaresNonPesticide, ct)
                || (declaresNonPesticide && await queries.HasResourceEvidenceAsync(scope.ZoneId, resourceId, PhiEvidenceKind.Application, ct)))
            {
                return Result.Failure(PhiEvidenceErrors.InvalidContent);
            }
        }

        return Result.Success();
    }
}

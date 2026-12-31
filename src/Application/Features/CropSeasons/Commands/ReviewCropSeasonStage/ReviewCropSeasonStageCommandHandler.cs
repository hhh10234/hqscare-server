using System.Globalization;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.CareTasks.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.ReviewCropSeasonStage;

internal sealed class ReviewCropSeasonStageCommandHandler(
    ICropSeasonRepository cropSeasonRepository,
    ICropSeasonQueries cropSeasonQueries,
    IStageLockTransactionManager stageLockTransactionManager,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    PendingCareTaskMaterializer? pendingCareTaskMaterializer = null,
    IUserRepository? users = null)
    : IRequestHandler<ReviewCropSeasonStageCommand, Result<ReviewStageResponse>>
{
    public async Task<Result<ReviewStageResponse>> Handle(
        ReviewCropSeasonStageCommand request,
        CancellationToken cancellationToken)
    {
        if (!SeasonAuthority.CanManage(currentUser))
        {
            return Result.Failure<ReviewStageResponse>(SeasonAuthority.Forbidden);
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<ReviewStageResponse>(CommonErrors.ConcurrencyConflict);
        }

        // Tier 4: existence & ownership check before stale-token precheck and stage locking.
        var initialSeason = await cropSeasonRepository.GetForStageReviewPrecheckAsync(request.Id, cancellationToken);
        if (initialSeason is null || initialSeason.Zone?.MemberOrchard is null || initialSeason.Zone.MemberOrchard.OwnerId is null)
        {
            return Result.Failure<ReviewStageResponse>(CropSeasonErrors.NotFound(request.Id));
        }

        // Tier 5: fast stale-token precheck before acquiring SQL UPDLOCK, HOLDLOCK.
        if (!initialSeason.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<ReviewStageResponse>(CommonErrors.ConcurrencyConflict);
        }

        var decision = request.Decision == "Keep"
            ? StageReviewDecision.Keep
            : StageReviewDecision.Transition;

        var stageLock = await stageLockTransactionManager.BeginStageLockAsync(request.StageId, cancellationToken);
        try
        {
            var (season, previousReviewsCount) = await cropSeasonRepository.GetForStageReviewAsync(
                request.Id,
                request.StageId,
                decision,
                originalRowVersion,
                cancellationToken);

            if (season is null || season.Zone?.MemberOrchard is null || season.Zone.MemberOrchard.OwnerId is null)
            {
                return await FailWithRollbackAsync(stageLock, CropSeasonErrors.NotFound(request.Id));
            }

            if (season.Zone.MemberOrchard.Status != OrchardStatus.Active
                || users is not null && await users.GetByIdAsync(season.Zone.MemberOrchard.OwnerId.Value, cancellationToken)
                    is not { IsActive: true, IsDeleted: false, Role: HQSCare.Domain.Constants.Roles.OrchardOwner })
            {
                return await FailWithRollbackAsync(stageLock, CropSeasonErrors.NotFound(request.Id));
            }

            if (!season.RowVersion.SequenceEqual(originalRowVersion))
            {
                return await FailWithRollbackAsync(stageLock, CommonErrors.ConcurrencyConflict);
            }

            // Tier 6: target stage must belong to this season.
            var currentStage = season.Stages.FirstOrDefault(s => s.Id == request.StageId);
            if (currentStage is null)
            {
                return await FailWithRollbackAsync(stageLock, CropSeasonErrors.StageNotFound);
            }

            // Tier 7: active season -> active stage.
            if (season.Status != CropSeasonStatus.Active)
            {
                return await FailWithRollbackAsync(stageLock, CropSeasonErrors.SeasonNotActive);
            }

            if (currentStage.Status != CropSeasonStageStatus.Active)
            {
                return await FailWithRollbackAsync(stageLock, CropSeasonErrors.InvalidStageTransition);
            }

            // Tier 8: reviewDate bounds against stage.StartDate and season.EndDate.
            var reviewDate = request.ReviewDate!.Value;
            if (!currentStage.StartDate.HasValue
                || reviewDate < currentStage.StartDate.Value
                || (season.EndDate.HasValue && reviewDate > season.EndDate.Value))
            {
                return await FailWithRollbackAsync(stageLock, CropSeasonErrors.InvalidDates);
            }

            var observations = request.FieldObservations!.Trim();
            var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
            DateOnly? normalizedNextReviewDate = decision == StageReviewDecision.Keep ? request.NextReviewDate : null;

            CropSeasonStage? nextActivatedStage = null;
            List<ExpectedCare> newExpectedCares = [];
            IReadOnlyDictionary<Guid, DateOnly>? nextStageOneTimeDates = null;

            if (decision == StageReviewDecision.Keep)
            {
                if (season.EndDate.HasValue && normalizedNextReviewDate!.Value > season.EndDate.Value)
                {
                    return await FailWithRollbackAsync(stageLock, CropSeasonErrors.InvalidDates);
                }
            }
            else
            {
                // Strict Transition order: task gate -> next stage -> pinned baseline -> map membership -> coverage -> map dates.
                var hasUnfinishedTasks = await cropSeasonQueries.HasUnfinishedTasksForStageAsync(currentStage.Id, cancellationToken);
                if (hasUnfinishedTasks)
                {
                    return await FailWithRollbackAsync(stageLock, CropSeasonErrors.UnfinishedTasksRemain);
                }

                var nextStage = season.Stages
                    .Where(s => s.StageOrder > currentStage.StageOrder && s.Status == CropSeasonStageStatus.NotStarted)
                    .OrderBy(s => s.StageOrder)
                    .FirstOrDefault();

                if (nextStage is null)
                {
                    return await FailWithRollbackAsync(stageLock, CropSeasonErrors.InvalidStageTransition);
                }

                if (season.BaselineLifecycle is null)
                {
                    return await FailWithRollbackAsync(stageLock, CropSeasonErrors.BaselineLifecycleRequired);
                }

                if (season.BaselineLifecycle.Id != season.BaselineLifecycleId)
                {
                    return await FailWithRollbackAsync(stageLock, CropSeasonErrors.BaselineLifecycleMismatch);
                }

                var currentLifecycleStage = season.BaselineLifecycle.Stages
                    .FirstOrDefault(s => s.Id == season.CurrentLifecycleStageId);
                if (currentLifecycleStage is null)
                {
                    return await FailWithRollbackAsync(stageLock, CropSeasonErrors.LifecycleStageNotFound);
                }

                var nextSeasonalStage = currentLifecycleStage.SeasonalStages
                    .FirstOrDefault(s => s.Id == nextStage.SeasonalStageId);
                if (nextSeasonalStage is null)
                {
                    return await FailWithRollbackAsync(stageLock, CropSeasonErrors.SeasonalStageNotFound);
                }

                var oneTimeActionIds = nextSeasonalStage.CareActions
                    .Where(a => a.Recurrence == CareActionRecurrence.OneTime)
                    .Select(a => a.Id)
                    .ToHashSet();

                var submittedMap = request.NextStageOneTimeDates;
                if (submittedMap is not null)
                {
                    foreach (var actionId in submittedMap.Keys)
                    {
                        if (!oneTimeActionIds.Contains(actionId))
                        {
                            return await FailWithRollbackAsync(stageLock, CropSeasonErrors.InvalidCareActionInOneTimeDates);
                        }
                    }
                }

                foreach (var requiredActionId in oneTimeActionIds)
                {
                    if (submittedMap is null || !submittedMap.ContainsKey(requiredActionId))
                    {
                        return await FailWithRollbackAsync(stageLock, CropSeasonErrors.OneTimeExpectedDateRequired);
                    }
                }

                if (submittedMap is not null)
                {
                    foreach (var expectedDate in submittedMap.Values)
                    {
                        if (expectedDate < reviewDate || (season.EndDate.HasValue && expectedDate > season.EndDate.Value))
                        {
                            return await FailWithRollbackAsync(stageLock, CropSeasonErrors.InvalidDates);
                        }
                    }
                }

                nextActivatedStage = nextStage;
                nextStageOneTimeDates = submittedMap;
            }

            var previousStageStatus = currentStage.Status.ToString();

            var reviewResult = season.ReviewStageTransition(
                currentStage.Id,
                reviewDate,
                observations,
                decision,
                reason,
                normalizedNextReviewDate,
                allTasksFinishedOrCancelled: true,
                baselineLifecycle: season.BaselineLifecycle,
                nextStageOneTimeDates: nextStageOneTimeDates);

            if (reviewResult.IsFailure)
            {
                return await FailWithRollbackAsync(stageLock, reviewResult.Error);
            }

            var review = reviewResult.Value;
            if (nextActivatedStage is not null)
            {
                newExpectedCares = nextActivatedStage.ExpectedCares.ToList();
            }

            cropSeasonRepository.TrackStageReview(
                season,
                currentStage,
                review,
                nextActivatedStage,
                newExpectedCares);

            IReadOnlyList<Guid> pendingTaskIds = [];
            if (nextActivatedStage is not null && pendingCareTaskMaterializer is not null)
            {
                var pending = await pendingCareTaskMaterializer.MaterializeAsync(season.Zone.MemberOrchardId, season.Id,
                    nextActivatedStage, newExpectedCares, timeProvider.GetUtcNow(), cancellationToken);
                if (pending.IsFailure)
                {
                    return await FailWithRollbackAsync(stageLock, pending.Error);
                }

                pendingTaskIds = pending.Value.Values.ToList();
            }

            var oldValues = JsonSerializer.Serialize(new
            {
                stageStatus = previousStageStatus,
                reviewsCount = previousReviewsCount
            });

            var newValues = JsonSerializer.Serialize(new
            {
                stageReviewId = review.Id,
                cropSeasonStageId = currentStage.Id,
                decision = decision.ToString(),
                reviewDate = review.ReviewDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                nextReviewDate = review.NextReviewDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                previousStageStatus,
                newStageStatus = currentStage.Status.ToString(),
                nextActivatedStageId = nextActivatedStage?.Id,
                expectedCaresGeneratedCount = newExpectedCares.Count
            });

            var history = ChangeHistory.Create(
                entityType: "CropSeason",
                entityId: season.Id,
                action: "Update",
                changedFields: nextActivatedStage is null
                    ? "StageReviews"
                    : "StageReviews,Stages,ExpectedCares",
                oldValues: oldValues,
                newValues: newValues,
                reason: review.Reason,
                changedBy: currentUser.Id,
                actorType: ActorType.User,
                changedAt: timeProvider.GetUtcNow(),
                clientIp: clientIpProvider.ClientIp);

            await changeHistoryRepository.AddAsync(history, cancellationToken);

            var response = new ReviewStageResponse(() => RowVersionHelper.ToBase64(season.RowVersion))
            {
                StageReviewId = review.Id,
                CropSeasonId = season.Id,
                CropSeasonStageId = currentStage.Id,
                ReviewDate = review.ReviewDate,
                FieldObservations = review.FieldObservations,
                Decision = decision.ToString(),
                Reason = review.Reason,
                NextReviewDate = review.NextReviewDate,
                CurrentStageStatus = currentStage.Status.ToString(),
                NextActivatedStage = nextActivatedStage is null
                    ? null
                    : new NextActivatedStageResponse
                    {
                        StageId = nextActivatedStage.Id,
                        StageName = nextActivatedStage.StageName,
                        StageOrder = nextActivatedStage.StageOrder,
                        Status = nextActivatedStage.Status.ToString(),
                        StartDate = nextActivatedStage.StartDate!.Value,
                        ExpectedReviewDate = nextActivatedStage.ExpectedReviewDate,
                        ExpectedCaresCount = newExpectedCares.Count,
                        PendingCareTaskIds = pendingTaskIds
                    }
            };

            return Result.Success(response);
        }
        catch
        {
            await stageLock.RollbackAsync(CancellationToken.None);
            await stageLock.DisposeAsync();
            throw;
        }
    }

    private static async Task<Result<ReviewStageResponse>> FailWithRollbackAsync(
        IStageLockTransactionScope stageLock,
        Error error)
    {
        await stageLock.RollbackAsync(CancellationToken.None);
        await stageLock.DisposeAsync();
        return Result.Failure<ReviewStageResponse>(error);
    }
}

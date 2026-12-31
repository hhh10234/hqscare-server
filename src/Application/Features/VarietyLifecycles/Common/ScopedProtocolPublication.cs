using System.Security.Cryptography;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Queries.PreviewProtocol;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.VarietyLifecycles.Common;

internal sealed class ScopedProtocolPublication(
    OrchardProtocolRollout rollout,
    IVarietyLifecycleRepository lifecycles,
    IProtocolOrchardScopeRepository scopes,
    IMemberOrchardRepository orchards,
    IVarietyQueries varieties,
    IProtocolImpactQueries impacts,
    IInputProductRepository products,
    IUserRepository users,
    IProtocolAdoptionRepository adoptions,
    INotificationRepository notifications,
    IChangeHistoryRepository history,
    ICurrentUser currentUser,
    IClientIpProvider clientIp,
    TimeProvider clock)
{
    public bool Enabled => rollout.Enabled;

    public Task<bool> HasFinalScopesAsync(Guid varietyId, CancellationToken ct)
        => scopes.HasFinalScopesAsync(varietyId, ct);

    public async Task<Result<ProtocolImpactResponse>> PreviewAsync(ProtocolPublicationProposal proposal, CancellationToken ct)
    {
        if (!Enabled)
        {
            return Result.Success(new ProtocolImpactResponse(false, null, [], []));
        }

        var preparation = await PrepareAsync(proposal, clock.GetVietnamToday(), ct);
        if (preparation.IsFailure)
        {
            return Result.Failure<ProtocolImpactResponse>(preparation.Error);
        }

        return Result.Success(preparation.Value.ToResponse());
    }

    public async Task<Result<ScopedProtocolSave>> SaveAsync(ProtocolPublicationProposal proposal, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = now.ToVietnamDate();
        var preparation = await PrepareAsync(proposal, today, ct);
        if (preparation.IsFailure)
        {
            return Result.Failure<ScopedProtocolSave>(preparation.Error);
        }

        var prepared = preparation.Value;
        if (proposal.Publish)
        {
            if (prepared.Decisions.Any(decision => decision.Conflict))
            {
                return Result.Failure<ScopedProtocolSave>(VarietyLifecycleErrors.ScopeConflict);
            }

            if (!string.Equals(prepared.Token, proposal.ImpactToken, StringComparison.Ordinal))
            {
                return Result.Failure<ScopedProtocolSave>(VarietyLifecycleErrors.ImpactChanged);
            }
        }

        var oldValues = prepared.Target is null ? null : ProtocolPublicationHelper.SerializeMetadataSnapshot(prepared.Target);
        var previousRanges = prepared.Decisions.Where(decision => decision.Change && decision.Previous is not null)
            .Select(decision => new
            {
                decision.Previous!.Id,
                decision.Previous.MemberOrchardId,
                decision.Previous.ValidFrom,
                decision.Previous.ValidTo,
            }).ToArray();
        var draft = await PrepareDraftAsync(prepared, proposal, ct);
        if (draft.IsFailure)
        {
            return Result.Failure<ScopedProtocolSave>(draft.Error);
        }

        var lifecycle = draft.Value;
        scopes.RemoveDraftScopes(lifecycle.Id, prepared.Scopes);
        var writtenScopes = new List<ProtocolOrchardScope>();
        if (proposal.Publish)
        {
            var approver = await users.GetByIdAsync(currentUser.Id, ct);
            var publish = lifecycle.PublishDraft(today, currentUser.Id, approver?.FullName ?? "Cooperative Representative",
                proposal.ApproverTechnicalTitle!, proposal.ApproverCredentialRef!, now, orchardScoped: true);
            if (publish.IsFailure)
            {
                return Result.Failure<ScopedProtocolSave>(publish.Error);
            }

            foreach (var decision in prepared.Decisions.Where(decision => decision.Change))
            {
                var previous = decision.Previous;
                previous?.EndBefore(proposal.EffectiveDate);
                writtenScopes.Add(ProtocolOrchardScope.Create(lifecycle, decision.Response.MemberOrchardId, proposal.EffectiveDate,
                    decision.Exclude ? null : proposal.EffectiveTo,
                    decision.Exclude ? ProtocolOrchardScopeState.Excluded : ProtocolOrchardScopeState.Granted,
                    proposal.Reason?.Trim(), previous?.Id));
            }

            await ProtocolPublicationHelper.IssueAdoptionsAndNotificationsAsync(
                lifecycle, prepared.TargetOrchards, adoptions, notifications, now, ct, scopedPublication: true);
        }
        else
        {
            foreach (var orchardId in proposal.Designated.Except(proposal.Excluded))
            {
                writtenScopes.Add(ProtocolOrchardScope.Create(lifecycle, orchardId, proposal.EffectiveDate,
                    proposal.EffectiveTo, ProtocolOrchardScopeState.Proposed, null, null));
            }

            foreach (var orchardId in proposal.Excluded)
            {
                writtenScopes.Add(ProtocolOrchardScope.Create(lifecycle, orchardId, proposal.EffectiveDate,
                    proposal.EffectiveTo, ProtocolOrchardScopeState.Proposed, proposal.Reason?.Trim(), null));
            }
        }

        foreach (var scope in writtenScopes)
        {
            scopes.Add(scope);
        }

        var auditReason = proposal.Reason ?? proposal.ChangeSummary;
        var auditValues = JsonSerializer.Serialize(new
        {
            lifecycle.BaseLifecycleId,
            lifecycle.Version,
            lifecycle.Status,
            lifecycle.EffectiveDate,
            lifecycle.EffectiveTo,
            lifecycle.ReviewOn,
            lifecycle.ScopeType,
            Operation = proposal.Publish ? "Publish" : "SaveDraft",
            Reason = auditReason,
            PreviousRanges = previousRanges,
            Affected = prepared.Decisions.Where(decision => decision.Change).Select(decision => decision.Response),
        });
        var shortReason = auditReason is { Length: > ChangeHistory.MaxReasonLength }
            ? auditReason[..ChangeHistory.MaxReasonLength] : auditReason;
        await history.AddAsync(ChangeHistory.Create(nameof(VarietyLifecycle), lifecycle.Id,
            lifecycle == prepared.Target ? "Update" : "Create", null, oldValues, auditValues,
            shortReason, currentUser.Id, ActorType.User, now, clientIp.ClientIp), ct);

        var orchardNames = prepared.Decisions.ToDictionary(
            decision => decision.Response.MemberOrchardId, decision => decision.Response.OrchardName);
        var scopeRows = writtenScopes.Select(scope => new ProtocolOrchardScopeResponse(
                scope.MemberOrchardId, orchardNames[scope.MemberOrchardId], scope.ValidFrom,
                scope.ValidTo, scope.State, scope.Reason))
            .OrderBy(scope => scope.OrchardName)
            .ThenBy(scope => scope.ValidFrom)
            .ToArray();
        // Publish validation excludes overlaps and inactive orchards from successful assignments.
        var isCurrent = proposal.EffectiveDate == today
            && writtenScopes.Any(scope => scope.State == ProtocolOrchardScopeState.Granted);
        var availability = lifecycle.Status == ProtocolLifecycleStatus.Draft ? "Draft"
            : isCurrent ? "Current version"
            : lifecycle.EffectiveDate > today ? "Scheduled version" : "Historical version";

        return Result.Success(new ScopedProtocolSave(lifecycle, prepared.VarietyName, prepared.FruitTypeName,
            orchardNames, scopeRows, isCurrent, availability));
    }

    private async Task<Result<PreparedPublication>> PrepareAsync(
        ProtocolPublicationProposal proposal, DateOnly today, CancellationToken ct)
    {
        if (proposal.EffectiveTo < proposal.EffectiveDate || proposal.Publish && proposal.EffectiveDate < today)
        {
            return Result.Failure<PreparedPublication>(VarietyLifecycleErrors.InvalidEffectiveRange);
        }

        if (proposal.Excluded.Count > 0 && string.IsNullOrWhiteSpace(proposal.Reason))
        {
            return Result.Failure<PreparedPublication>(VarietyLifecycleErrors.ChangeSummaryRequired);
        }

        VarietyLifecycle? target = null;
        if (proposal.TargetId is { } targetId)
        {
            target = await lifecycles.GetWithStagesByIdAsync(targetId, ct);
            if (target is null)
            {
                return Result.Failure<PreparedPublication>(VarietyLifecycleErrors.NotFound(targetId));
            }

            if (!RowVersionHelper.TryParse(proposal.RowVersion, out var original)
                || !target.RowVersion.AsSpan().SequenceEqual(original))
            {
                return Result.Failure<PreparedPublication>(CommonErrors.ConcurrencyConflict);
            }

            if (target.Status is not (ProtocolLifecycleStatus.Draft or ProtocolLifecycleStatus.Published))
            {
                return Result.Failure<PreparedPublication>(VarietyLifecycleErrors.CannotUpdateHistoricalVersion);
            }
        }

        var varietyId = target?.VarietyId ?? proposal.VarietyId!.Value;
        var variety = await varieties.GetByIdAsync(varietyId, ct);
        if (variety is null)
        {
            return Result.Failure<PreparedPublication>(VarietyErrors.NotFound(varietyId));
        }

        var resolved = await ProtocolPublicationHelper.ResolveTargetOrchardsAsync(
            proposal.ScopeType, varietyId, proposal.Designated, orchards, ct);
        if (resolved.IsFailure)
        {
            return Result.Failure<PreparedPublication>(resolved.Error);
        }

        var activeProducts = await ProtocolPublicationHelper.LoadAndValidateInputProductsAsync(proposal.Stages, products, ct);
        if (activeProducts.IsFailure)
        {
            return Result.Failure<PreparedPublication>(activeProducts.Error);
        }

        var phiReference = target?.BaseLifecycleId is { } baseId ? await lifecycles.GetWithStagesByIdAsync(baseId, ct) : target;
        if (phiReference is not null)
        {
            var phi = ProtocolPublicationHelper.ValidatePhiTransition(phiReference, proposal.Stages, activeProducts.Value);
            if (phi.IsFailure)
            {
                return Result.Failure<PreparedPublication>(phi.Error);
            }
        }

        if (proposal.Publish && await impacts.HasUnmappedAsync(varietyId, today, ct))
        {
            return Result.Failure<PreparedPublication>(VarietyLifecycleErrors.ScopeConflict);
        }

        var loadedScopes = await scopes.LoadAsync(varietyId, ct);
        var excluded = proposal.Excluded.ToHashSet();
        var targets = resolved.Value.Where(orchard => !excluded.Contains(orchard.Id)).ToArray();
        var targetIds = targets.Select(orchard => orchard.Id).ToHashSet();
        var relevantScopes = loadedScopes.Where(scope => scope.State is not (ProtocolOrchardScopeState.Proposed or ProtocolOrchardScopeState.Cancelled)
            && (scope.ValidTo is null || scope.ValidTo >= proposal.EffectiveDate)).ToArray();
        var orchardIds = targetIds.Concat(excluded).Concat(relevantScopes.Select(scope => scope.MemberOrchardId)).Distinct().ToArray();
        var orchardRows = await impacts.ReadOrchardsAsync(varietyId, orchardIds, ct);
        var knownIds = orchardRows.Select(orchard => orchard.Id).ToHashSet();
        var missing = orchardIds.FirstOrDefault(id => !knownIds.Contains(id));
        if (missing != Guid.Empty)
        {
            return Result.Failure<PreparedPublication>(MemberOrchardErrors.NotFound(missing));
        }

        var byOrchard = relevantScopes.ToLookup(scope => scope.MemberOrchardId);
        var versionNumbers = await impacts.ReadVersionNumbersAsync(
            relevantScopes.Select(scope => scope.VarietyLifecycleId).Distinct().ToArray(), ct);
        var nextVersion = target?.Status == ProtocolLifecycleStatus.Draft
            ? target.Version : await scopes.GetNextVersionAsync(varietyId, ct);
        var decisions = orchardRows.Select(orchard => Decide(orchard, byOrchard[orchard.Id],
            targetIds.Contains(orchard.Id), excluded.Contains(orchard.Id), proposal, target, versionNumbers, nextVersion)).ToArray();
        var material = new
        {
            Actor = currentUser.Id,
            Today = today,
            NextVersion = nextVersion,
            Proposal = proposal with { ImpactToken = null },
            Orchards = orchardRows,
            Scopes = relevantScopes.OrderBy(scope => scope.Id).Select(scope => new { scope.Id, scope.RowVersion }),
            Products = activeProducts.Value.OrderBy(product => product.Key).Select(product => new { product.Key, product.Value.RowVersion }),
        };
        var token = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(material)));
        return Result.Success(new PreparedPublication(varietyId, variety.Name, variety.FruitTypeName,
            target, activeProducts.Value, loadedScopes, targets, decisions, nextVersion, token));
    }

    private async Task<Result<VarietyLifecycle>> PrepareDraftAsync(
        PreparedPublication prepared, ProtocolPublicationProposal proposal, CancellationToken ct)
    {
        var target = prepared.Target;
        var protocolName = proposal.ProtocolName ?? target?.ProtocolName ?? string.Empty;
        var standardCode = proposal.Publish ? VarietyLifecycle.CurrentStandardCode
            : proposal.StandardCode ?? target?.StandardCode ?? VarietyLifecycle.CurrentStandardCode;
        var standardVersion = proposal.Publish ? VarietyLifecycle.CurrentStandardVersion
            : proposal.StandardVersion ?? target?.StandardVersion ?? VarietyLifecycle.CurrentStandardVersion;
        var summary = proposal.ChangeSummary ?? proposal.Reason ?? target?.ChangeSummary;
        var isExistingDraft = target?.Status == ProtocolLifecycleStatus.Draft;
        VarietyLifecycle lifecycle;
        if (isExistingDraft)
        {
            lifecycle = target!;
            lifecycles.SetOriginalRowVersion(lifecycle, lifecycle.RowVersion);
            var update = lifecycle.UpdateDraftMetadata(protocolName, proposal.EffectiveDate, standardCode, standardVersion,
                proposal.TechnicalReference, proposal.ScopeType, summary);
            if (update.IsFailure)
            {
                return Result.Failure<VarietyLifecycle>(update.Error);
            }
        }
        else
        {
            if (target is null && await lifecycles.ExistsByVarietyAsync(prepared.VarietyId, ct)
                || target is not null && await scopes.HasRevisionDraftAsync(target.Id, ct))
            {
                return Result.Failure<VarietyLifecycle>(VarietyLifecycleErrors.ActiveLifecycleAlreadyExists);
            }

            var created = VarietyLifecycle.CreateDraft(prepared.VarietyId, proposal.ProtocolCode ?? target!.ProtocolCode,
                protocolName, proposal.EffectiveDate, standardCode, standardVersion, proposal.TechnicalReference,
                proposal.ScopeType, summary, prepared.NextVersion, target?.Id);
            if (created.IsFailure)
            {
                return created;
            }

            lifecycle = created.Value;
        }

        var validity = lifecycle.SetDraftValidity(proposal.EffectiveTo, proposal.ReviewOn);
        if (validity.IsFailure)
        {
            return Result.Failure<VarietyLifecycle>(validity.Error);
        }

        var stages = ProtocolPublicationHelper.PopulateStages(lifecycle, proposal.Stages, prepared.Products);
        if (stages.IsFailure)
        {
            return Result.Failure<VarietyLifecycle>(stages.Error);
        }

        if (isExistingDraft)
        {
            lifecycles.TrackDraftStageReplacement(lifecycle);
        }
        else
        {
            await lifecycles.AddAsync(lifecycle, ct);
        }

        return Result.Success(lifecycle);
    }

    private static PublicationDecision Decide(
        ProtocolImpactOrchard orchard, IEnumerable<ProtocolOrchardScope> priorScopes, bool assign, bool exclude,
        ProtocolPublicationProposal proposal, VarietyLifecycle? target, IReadOnlyDictionary<Guid, int> versionNumbers, int nextVersion)
    {
        var change = assign || exclude;
        var end = exclude ? null : proposal.EffectiveTo;
        var overlapping = priorScopes.Where(scope => end is null || scope.ValidFrom <= end).ToArray();
        var previous = overlapping.Where(scope => scope.ValidFrom <= proposal.EffectiveDate)
            .OrderByDescending(scope => scope.ValidFrom).FirstOrDefault();
        var conflict = change && (!orchard.Active || overlapping.Length > 1
            || overlapping.Any(scope => scope.ValidFrom >= proposal.EffectiveDate || scope.State == ProtocolOrchardScopeState.Suspended));
        var priorVersionId = previous?.State == ProtocolOrchardScopeState.Granted ? previous.VarietyLifecycleId : (Guid?)null;
        var decision = conflict ? "Conflict" : exclude ? "Exclude" : assign
            ? (orchard.HasActivePlant ? "Assign" : "Prepare") : priorVersionId.HasValue ? "Keep" : "Unavailable";
        var proposedId = assign && target?.Status == ProtocolLifecycleStatus.Draft ? target.Id : (Guid?)null;
        int? previousVersion = priorVersionId.HasValue && versionNumbers.TryGetValue(priorVersionId.Value, out var version)
            ? version : null;
        var response = new ProtocolOrchardImpactResponse(orchard.Id, orchard.Name, priorVersionId, proposedId,
            previousVersion, assign ? nextVersion : null, decision, orchard.HasActivePlant,
            orchard.Seasons.Count, orchard.Seasons.Count(season => !season.HasPlan));
        return new PublicationDecision(previous, change, exclude, conflict, response);
    }

    private sealed record PublicationDecision(
        ProtocolOrchardScope? Previous, bool Change, bool Exclude, bool Conflict, ProtocolOrchardImpactResponse Response);

    private sealed record PreparedPublication(
        Guid VarietyId, string VarietyName, string FruitTypeName, VarietyLifecycle? Target,
        IReadOnlyDictionary<Guid, InputProduct> Products, IReadOnlyList<ProtocolOrchardScope> Scopes,
        IReadOnlyList<MemberOrchard> TargetOrchards, IReadOnlyList<PublicationDecision> Decisions, int NextVersion, string Token)
    {
        public ProtocolImpactResponse ToResponse() => new(true, Token, Decisions.Select(decision => decision.Response).ToArray(),
            Decisions.Where(decision => decision.Conflict).Select(decision => decision.Response.MemberOrchardId).ToArray());
    }
}

internal sealed record ScopedProtocolSave(
    VarietyLifecycle Lifecycle, string VarietyName, string FruitTypeName, IReadOnlyDictionary<Guid, string> OrchardNames,
    IReadOnlyList<ProtocolOrchardScopeResponse> ScopeRows, bool IsCurrent, string Availability);

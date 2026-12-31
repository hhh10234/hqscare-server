using System.Security.Cryptography;
using System.Text.Json;
using FluentValidation;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.VarietyLifecycles.Queries.PreviewProtocol;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Common;

public sealed record ExtendProtocolCommand(Guid LifecycleId, Guid[]? OrchardIds, string? Reason, string? ImpactToken)
    : ICommand<Result<GrantPreview>>;

public sealed record GrantPreview(DateOnly Today, string ImpactToken, IReadOnlyList<GrantOption> Options,
    string? BlockedReason = null);
public sealed record GrantOption(TechnicalOrchard Orchard, bool HasPlants, int? CurrentVersion, string Decision,
    DateTimeOffset? AssignedAt, DateOnly? ValidTo);

public sealed class ExtendProtocolCommandValidator : AbstractValidator<ExtendProtocolCommand>
{
    public ExtendProtocolCommandValidator()
    {
        RuleFor(x => x.LifecycleId).NotEmpty().WithErrorCode(Validation.VarietyLifecycleValidationCodes.IdRequired);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(Validation.VarietyLifecycleValidationCodes.ReasonTooLong);
        RuleFor(x => x.OrchardIds).Must(ids => ids is null || ids.Length <= 500 && !ids.Contains(Guid.Empty))
            .WithErrorCode(Validation.VarietyLifecycleValidationCodes.DesignatedOrchardsInvalidId);
    }
}

internal sealed class ExtendProtocolCommandHandler(
    IProtocolImpactQueries impacts, IProtocolOrchardScopeRepository scopes, IVarietyLifecycleRepository protocols,
    IMemberOrchardRepository orchards, IProtocolAdoptionRepository adoptions, INotificationRepository notifications,
    IChangeHistoryRepository history, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock,
    OrchardProtocolRollout rollout) : IRequestHandler<ExtendProtocolCommand, Result<GrantPreview>>
{
    public async Task<Result<GrantPreview>> Handle(ExtendProtocolCommand request, CancellationToken ct)
    {
        if (!SeasonAuthority.CanManage(actor))
        {
            return Result.Failure<GrantPreview>(SeasonAuthority.Forbidden);
        }

        var source = await protocols.GetWithStagesByIdAsync(request.LifecycleId, ct);
        if (source is null)
        {
            return Result.Failure<GrantPreview>(VarietyLifecycleErrors.NotFound(request.LifecycleId));
        }

        var now = clock.GetUtcNow();
        var today = now.ToVietnamDate();
        var ids = (request.OrchardIds ?? []).Distinct().Order().ToArray();
        var rows = (await impacts.OrchardsAsync(ct)).Where(o => ids.Length == 0 || ids.Contains(o.Id)).ToArray();
        var facts = await impacts.ReadOrchardsAsync(source.VarietyId, rows.Select(o => o.Id).ToArray(), ct);
        var ranges = (await scopes.LoadAsync(source.VarietyId, ct)).Where(g => g.State != ProtocolOrchardScopeState.Proposed)
            .OrderBy(g => g.Id).ToArray();
        var versions = await impacts.ReadVersionNumbersAsync(ranges.Select(g => g.VarietyLifecycleId).Distinct().ToArray(), ct);
        var effective = ranges.Where(g => g.ValidFrom <= today && (g.ValidTo == null || g.ValidTo >= today)
            && g.State != ProtocolOrchardScopeState.Cancelled).ToLookup(g => g.MemberOrchardId);
        var available = ranges.Any(g => g.VarietyLifecycleId == source.Id && g.State == ProtocolOrchardScopeState.Granted
            && effective[g.MemberOrchardId].Count() == 1 && effective[g.MemberOrchardId].Contains(g)
            && ProtocolEligibility.HasAssignment(source, source.Adoptions.FirstOrDefault(a => a.MemberOrchardId == g.MemberOrchardId), g.MemberOrchardId));
        var unmapped = await impacts.UnmappedOrchardsAsync(source.VarietyId, today, ct);
        var blocked = !rollout.Enabled ? "Disabled" : ranges.Length == 0
            ? "Migration" : !available || source.ApprovedByUserId is null || source.ApprovedAt > now
                || ProtocolEligibility.CheckEffectiveDate(source, today).IsFailure ? "Unavailable" : null;
        var options = rows.Select(o =>
        {
            var hasPlants = facts.Any(f => f.Id == o.Id && f.HasActivePlant);
            var existing = source.Adoptions.FirstOrDefault(a => a.MemberOrchardId == o.Id);
            var current = effective[o.Id].ToArray();
            var live = current.FirstOrDefault(g => g.State == ProtocolOrchardScopeState.Granted);
            var relevant = ranges.Where(g => g.MemberOrchardId == o.Id).ToArray();
            var decision = current.Length > 1 ? "Conflict"
                : live?.VarietyLifecycleId == source.Id && ProtocolEligibility.HasAssignment(source, existing, o.Id) ? "Existing"
                : live is not null && live.VarietyLifecycleId != source.Id ? "OtherVersion"
                : !o.Active ? "Inactive" : o.OwnerId is null ? "NoOwner"
                : current.Length > 0 ? live is null ? "Excluded" : "Conflict"
                : unmapped.Contains(o.Id) ? "Unmapped"
                : existing is not null || relevant.Any(g => g.VarietyLifecycleId == source.Id && g.ValidFrom <= today) ? "Revoked"
                : relevant.Any(g => g.ValidFrom > today && g.State != ProtocolOrchardScopeState.Cancelled
                    && (source.EffectiveTo == null || g.ValidFrom <= source.EffectiveTo)) ? "Scheduled"
                : hasPlants ? "Assign" : "Prepare";
            return new GrantOption(o, hasPlants, live is null ? null : versions.GetValueOrDefault(live.VarietyLifecycleId),
                decision, existing?.AssignedAt, live is null ? source.EffectiveTo : live.ValidTo);
        }).ToArray();
        var token = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            actor.Id, Lifecycle = source.Id, source.RowVersion, today, ids, request.Reason, options, facts,
            blocked, Ranges = ranges.Select(g => g.RowVersion)
        })));
        var preview = new GrantPreview(today, token, options, blocked);
        if (request.ImpactToken is null)
        {
            return Result.Success(preview);
        }

        if (blocked is not null || ids.Length == 0 || rows.Length != ids.Length ||
            options.Any(o => o.Decision is not ("Existing" or "Assign" or "Prepare")))
        {
            return Result.Failure<GrantPreview>(VarietyLifecycleErrors.ImpactChanged);
        }
        if (options.All(o => o.Decision == "Existing"))
        {
            return Result.Success(preview);
        }
        if (token != request.ImpactToken)
        {
            return Result.Failure<GrantPreview>(VarietyLifecycleErrors.ImpactChanged);
        }
        if (source.ScopeType == ProtocolScopeType.DesignatedOrchards && string.IsNullOrWhiteSpace(request.Reason))
        {
            return Result.Failure<GrantPreview>(VarietyLifecycleErrors.ChangeSummaryRequired);
        }

        var targets = new List<MemberOrchard>();
        foreach (var option in options.Where(o => o.Decision != "Existing"))
        {
            var target = await orchards.GetByIdAsync(option.Orchard.Id, ct);
            if (target is null || target.OwnerId != option.Orchard.OwnerId || target.Status != OrchardStatus.Active)
            {
                return Result.Failure<GrantPreview>(VarietyLifecycleErrors.ImpactChanged);
            }
            targets.Add(target);
            var grant = ProtocolOrchardScope.Create(source, target.Id, today, source.EffectiveTo,
                ProtocolOrchardScopeState.Granted, request.Reason?.Trim(), null);
            scopes.Add(grant);
            await history.AddAsync(ChangeHistory.Create(nameof(ProtocolOrchardScope), grant.Id, "Create", null, null,
                JsonSerializer.Serialize(new { grant.VarietyLifecycleId, source.Version, grant.MemberOrchardId, target.OwnerId,
                    grant.ValidFrom, grant.ValidTo, option.Decision }), request.Reason?.Trim(), actor.Id, ActorType.User, now, ip.ClientIp), ct);
        }
        await ProtocolPublicationHelper.IssueAdoptionsAndNotificationsAsync(source, targets, adoptions, notifications, now, ct, true, today);
        return Result.Success(preview with { Options = options.Select(o => o with { AssignedAt = o.AssignedAt ?? now, Decision = "Existing" }).ToArray() });
    }
}

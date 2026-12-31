using System.Text.Json;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed partial class SeasonOperations
{
    private IQueryable<User> Successors => db.Users.Where(u => u.Role == Roles.OrchardOwner && u.IsActive && !u.IsDeleted
        && !db.MemberOrchards.Any(o => o.OwnerId == u.Id));

    private async Task<string?> HandoverAsync(CropSeason season, OperationInput input, DateTimeOffset now, CancellationToken ct)
    {
        var orchard = season.Zone!.MemberOrchard!;
        if (!Cooperative || !input.Required || orchard.OwnerId is not Guid previous
            || input.SubjectId is not Guid recipient || !await Successors.AnyAsync(u => u.Id == recipient, ct)
            || (await PreviewAsync(season, now.ToVietnamDate(), ct)).Revision != input.Revision
            || orchard.TransferOwnership(previous, recipient).IsFailure)
        {
            return null;
        }

        var open = await db.ExpectedCares.Where(c => c.CropSeasonStage!.CropSeason!.Zone!.MemberOrchardId == orchard.Id
            && c.CropSeasonStage.CropSeason.Status == CropSeasonStatus.Active
            && c.CropSeasonStage.Status == CropSeasonStageStatus.Active && c.VerifiedCareTaskId == null
            && c.ComplianceStatus != ExpectedCareComplianceStatus.Verified).ToListAsync(ct);
        var receipts = await db.ProtocolAdoptions.Where(a => a.MemberOrchardId == orchard.Id
            && a.AdoptionStatus == ProtocolAdoptionStatus.Adopted
            && a.VarietyLifecycle!.Status == ProtocolLifecycleStatus.Published).ToListAsync(ct);
        var before = JsonSerializer.Serialize(new
        {
            Owner = previous,
            Obligations = open.Select(c => new { c.Id, c.AssignedOwnerUserId }),
            Acknowledgments = receipts.Select(a => new { a.Id, a.AcknowledgedByUserId, a.AcknowledgedAt, a.AcknowledgmentSource })
        });
        foreach (var care in open)
        {
            care.ReassignOpenWork(recipient);
        }
        foreach (var receipt in receipts)
        {
            receipt.RequireNewOwnerAcknowledgment();
        }
        var after = JsonSerializer.Serialize(new { Owner = recipient, Obligations = open.Select(c => c.Id) });
        db.ChangeHistories.Add(ChangeHistory.Create(nameof(MemberOrchard), orchard.Id, "Update", "OwnerId", before, after,
            input.Reference, actor.Id, ActorType.User, now, null));
        db.Notifications.Add(Notification.Create(recipient, "SeasonPlanAssigned",
            $"Orchard handover: {orchard.OrchardName}. Please review the protocols and unfinished care tasks.",
            now, RecordTypeWhitelist.CropSeason, season.Id, $"handover:{input.RequestId}"));
        return after;
    }
}

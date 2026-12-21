using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Findings.Commands.ChangeFinding;

internal sealed class ChangeFindingCommandHandler(
    IFindingRepository findings, IMemberOrchardRepository orchards, IChangeHistoryRepository history,
    ICurrentUser user, TimeProvider clock, IClientIpProvider ip) : IRequestHandler<ChangeFindingCommand, Result>
{
    public async Task<Result> Handle(ChangeFindingCommand command, CancellationToken ct)
    {
        var orchard = await orchards.GetByIdAsync(command.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != user.Id)
        {
            return Result.Failure(MemberOrchardErrors.NotFound(command.OrchardId));
        }
        var finding = await findings.GetByIdAsync(command.Id, ct);
        if (finding is null || finding.MemberOrchardId != orchard.Id)
        {
            return Result.Failure(FindingErrors.NotFound(command.Id));
        }
        if (!RowVersionHelper.TryParse(command.RowVersion, out var version) || !finding.RowVersion.AsSpan().SequenceEqual(version))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var before = Snapshot(finding);
        var result = command.Correction is { } correction
            ? finding.CorrectDescription(correction.Description, correction.Notes)
            : finding.Cancel(await findings.HasCorrectiveTasksAsync(finding.Id, ct));
        if (result.IsFailure)
        {
            return result;
        }
        var after = Snapshot(finding);
        if (before != after)
        {
            findings.TouchRowVersion(finding, version);
            await history.AddAsync(ChangeHistory.Create(nameof(Finding), finding.Id, "Update",
                command.Correction is null ? "Status" : "Description,Notes", before, after,
                reason: command.Reason.Trim(), changedBy: user.Id, actorType: ActorType.User,
                changedAt: clock.GetUtcNow(), clientIp: ip.ClientIp), ct);
        }
        return Result.Success();
    }

    private static string Snapshot(Finding finding) =>
        JsonSerializer.Serialize(new { finding.Description, finding.Notes, finding.Status });
}

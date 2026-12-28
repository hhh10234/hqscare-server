using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Commands.DecideDeliveryHold;

internal sealed class DecideDeliveryHoldCommandHandler(
    IDeliveryHoldRepository holds, ICropSeasonRepository seasons, IUserRepository users,
    IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<DecideDeliveryHoldCommand, Result<DeliveryHoldResponse>>
{
    public async Task<Result<DeliveryHoldResponse>> Handle(DecideDeliveryHoldCommand request, CancellationToken ct)
    {
        var input = request.Decision;
        if (await seasons.GetByIdAsync(request.CropSeasonId, ct) is null)
        {
            return Result.Failure<DeliveryHoldResponse>(DeliveryHoldErrors.NotFound);
        }

        var active = await users.GetActiveCooperativeRepresentativeIdsAsync(ct);
        if (!active.Contains(actor.Id))
        {
            return Result.Failure<DeliveryHoldResponse>(DeliveryHoldErrors.NotFound);
        }

        var hold = await holds.FindAsync(request.CropSeasonId, input.RequestId, ct);
        var now = clock.GetUtcNow();
        var changed = false;
        if (input.ReleaseReference is not null)
        {
            if (hold is null)
            {
                return Result.Failure<DeliveryHoldResponse>(DeliveryHoldErrors.NotFound);
            }

            var release = hold.Release(actor.Id, input.ReleaseReference, now);
            if (release.IsFailure)
            {
                return Result.Failure<DeliveryHoldResponse>(release.Error);
            }

            changed = release.Value;
        }
        else if (hold is null)
        {
            if (input.AssignedVerifierId is not Guid verifier || !active.Contains(verifier))
            {
                return Result.Failure<DeliveryHoldResponse>(DeliveryHoldErrors.Conflict);
            }

            var placed = DeliveryHold.Place(request.CropSeasonId, input.RequestId, input.Reason, actor.Id, verifier, now);
            if (placed.IsFailure)
            {
                return Result.Failure<DeliveryHoldResponse>(placed.Error);
            }

            hold = placed.Value;
            holds.Add(hold);
            changed = true;
        }
        else if (hold.HandlerId != actor.Id || hold.AssignedVerifierId != input.AssignedVerifierId
            || hold.Reason != input.Reason?.Trim())
        {
            return Result.Failure<DeliveryHoldResponse>(DeliveryHoldErrors.Conflict);
        }

        if (changed)
        {
            var data = JsonSerializer.Serialize(new
            {
                hold.RequestId, hold.CropSeasonId, hold.AssignedVerifierId, hold.HeldAt, hold.ReleasedAt, hold.ReleaseReference
            });
            await histories.AddAsync(ChangeHistory.Create(nameof(DeliveryHold), hold.Id,
                hold.ReleasedAt.HasValue ? "Update" : "Create", "DeliveryHold", null, data,
                hold.Reason, actor.Id, ActorType.User, now, ip.ClientIp), ct);
        }

        return Result.Success(new DeliveryHoldResponse(hold.RequestId, hold.Reason, hold.HeldAt, hold.ReleasedAt,
            hold.AssignedVerifierId == actor.Id && !hold.ReleasedAt.HasValue));
    }
}

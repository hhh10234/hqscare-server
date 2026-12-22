using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestGrades.Common;
using HQSCare.Application.Features.Varieties;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.HarvestGrades.Commands.RetireHarvestGrade;

internal sealed class RetireHarvestGradeCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IVarietyQueries varietyQueries,
    IHarvestGradeRepository gradeRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider clock) : IRequestHandler<RetireHarvestGradeCommand, Result>
{
    public async Task<Result> Handle(
        RetireHarvestGradeCommand request,
        CancellationToken cancellationToken)
    {
        var orchard = await orchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            // Harvest grades are private to the orchard owner; a foreign orchard must look like a missing one.
            return Result.Failure(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var variety = await varietyQueries.GetByIdAsync(request.VarietyId, cancellationToken);
        if (variety is null)
        {
            return Result.Failure(VarietyErrors.NotFound(request.VarietyId));
        }

        var rowVersion = request.RowVersion ?? throw new InvalidOperationException("Row version must be validated before the handler runs.");

        var grade = await gradeRepository.GetForUpdateAsync(request.GradeId, rowVersion, cancellationToken);
        if (grade is null || grade.MemberOrchardId != orchard.Id || grade.VarietyId != request.VarietyId)
        {
            // A grade of another orchard or variety must look like a missing one.
            return Result.Failure(HarvestGradeErrors.NotFound(request.GradeId));
        }

        if (!grade.RowVersion.AsSpan().SequenceEqual(rowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var oldValues = JsonSerializer.Serialize(HarvestGradeAuditSnapshot.Of(grade));
        var retireResult = grade.Retire();
        if (retireResult.IsFailure)
        {
            return Result.Failure(retireResult.Error);
        }

        var history = ChangeHistory.Create(
            entityType: nameof(HarvestGrade),
            entityId: grade.Id,
            action: "StatusChange",
            changedFields: nameof(HarvestGrade.Status),
            oldValues: oldValues,
            newValues: JsonSerializer.Serialize(HarvestGradeAuditSnapshot.Of(grade)),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await historyRepository.AddAsync(history, cancellationToken);

        return Result.Success();
    }
}

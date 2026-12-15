using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestGrades.Common;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Varieties;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.HarvestGrades.Commands.DeleteHarvestGrade;

internal sealed class DeleteHarvestGradeCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IVarietyQueries varietyQueries,
    IHarvestGradeRepository gradeRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider clock) : IRequestHandler<DeleteHarvestGradeCommand, Result>
{
    public async Task<Result> Handle(
        DeleteHarvestGradeCommand request,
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

        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersion))
        {
            throw new InvalidOperationException("Row version must be validated before the handler runs.");
        }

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

        // A reference added after this check is caught when saving (FK violation -> HarvestGrade.CannotDeleteReferenced in UnitOfWork).
        if (await gradeRepository.IsUsedAsync(grade.Id, cancellationToken))
        {
            return Result.Failure(HarvestGradeErrors.CannotDeleteReferenced);
        }

        var history = ChangeHistory.Create(
            entityType: nameof(HarvestGrade),
            entityId: grade.Id,
            action: "Delete",
            changedFields: null,
            oldValues: JsonSerializer.Serialize(HarvestGradeAuditSnapshot.Of(grade)),
            newValues: null,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        gradeRepository.Remove(grade);
        await historyRepository.AddAsync(history, cancellationToken);

        return Result.Success();
    }
}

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

namespace HQSCare.Application.Features.HarvestGrades.Commands.UpdateHarvestGrade;

internal sealed class UpdateHarvestGradeCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IVarietyQueries varietyQueries,
    IHarvestGradeRepository gradeRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider clock) : IRequestHandler<UpdateHarvestGradeCommand, Result>
{
    public async Task<Result> Handle(
        UpdateHarvestGradeCommand request,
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

        var gradeName = request.GradeName?.Trim() ?? throw new InvalidOperationException("Grade name must be validated before the handler runs.");
        var gradeOrder = request.GradeOrder ?? throw new InvalidOperationException("Grade order must be validated before the handler runs.");

        if (await gradeRepository.ExistsByNameAsync(orchard.Id, request.VarietyId, gradeName, grade.Id, cancellationToken))
        {
            return Result.Failure(HarvestGradeErrors.DuplicateName);
        }

        var oldValues = JsonSerializer.Serialize(HarvestGradeAuditSnapshot.Of(grade));
        var updateResult = grade.Update(gradeName, gradeOrder, request.Description);
        if (updateResult.IsFailure)
        {
            return Result.Failure(updateResult.Error);
        }

        var history = ChangeHistory.Create(
            entityType: nameof(HarvestGrade),
            entityId: grade.Id,
            action: "Update",
            changedFields: HarvestGradeAuditSnapshot.Fields,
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

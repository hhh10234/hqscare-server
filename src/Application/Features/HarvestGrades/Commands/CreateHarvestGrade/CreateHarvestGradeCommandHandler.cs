using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestGrades.Common;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Application.Features.Varieties;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.HarvestGrades.Commands.CreateHarvestGrade;

internal sealed class CreateHarvestGradeCommandHandler(
    IMemberOrchardRepository orchardRepository,
    IVarietyQueries varietyQueries,
    IHarvestGradeRepository gradeRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider clock) : IRequestHandler<CreateHarvestGradeCommand, Result<CreateHarvestGradeResponse>>
{
    public async Task<Result<CreateHarvestGradeResponse>> Handle(
        CreateHarvestGradeCommand request,
        CancellationToken cancellationToken)
    {
        var orchard = await orchardRepository.GetByIdAsync(request.OrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            // Harvest grades are private to the orchard owner; a foreign orchard must look like a missing one.
            return Result.Failure<CreateHarvestGradeResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var variety = await varietyQueries.GetByIdAsync(request.VarietyId, cancellationToken);
        if (variety is null)
        {
            return Result.Failure<CreateHarvestGradeResponse>(VarietyErrors.NotFound(request.VarietyId));
        }

        if (variety.Status == MasterDataStatus.Inactive)
        {
            return Result.Failure<CreateHarvestGradeResponse>(VarietyErrors.Inactive);
        }

        if (await gradeRepository.CountByOrchardAndVarietyAsync(orchard.Id, request.VarietyId, cancellationToken) >= HarvestGrade.MaxGradesPerVariety)
        {
            return Result.Failure<CreateHarvestGradeResponse>(HarvestGradeErrors.LimitExceeded);
        }

        var gradeName = request.GradeName?.Trim() ?? throw new InvalidOperationException("Grade name must be validated before the handler runs.");
        var gradeOrder = request.GradeOrder ?? throw new InvalidOperationException("Grade order must be validated before the handler runs.");

        if (await gradeRepository.ExistsByNameAsync(orchard.Id, request.VarietyId, gradeName, null, cancellationToken))
        {
            // A concurrent create with the same name is rejected by the unique index and mapped to the same code in UnitOfWork.
            return Result.Failure<CreateHarvestGradeResponse>(HarvestGradeErrors.DuplicateName);
        }

        var createResult = HarvestGrade.Create(orchard.Id, request.VarietyId, gradeName, gradeOrder, request.Description);
        if (createResult.IsFailure)
        {
            return Result.Failure<CreateHarvestGradeResponse>(createResult.Error);
        }

        var grade = createResult.Value;
        await gradeRepository.AddAsync(grade, cancellationToken);

        var history = ChangeHistory.Create(
            entityType: nameof(HarvestGrade),
            entityId: grade.Id,
            action: "Create",
            changedFields: HarvestGradeAuditSnapshot.Fields,
            oldValues: null,
            newValues: JsonSerializer.Serialize(HarvestGradeAuditSnapshot.Of(grade)),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await historyRepository.AddAsync(history, cancellationToken);

        return Result.Success(new CreateHarvestGradeResponse(grade.Id));
    }
}

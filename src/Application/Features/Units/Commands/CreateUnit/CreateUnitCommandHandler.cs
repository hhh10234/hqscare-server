using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Units.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Units.Commands.CreateUnit;

internal sealed class CreateUnitCommandHandler(
    IUnitRepository repository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock)
    : IRequestHandler<CreateUnitCommand, Result<CreateUnitResponseDto>>
{
    public async Task<Result<CreateUnitResponseDto>> Handle(
        CreateUnitCommand request, CancellationToken cancellationToken)
    {
        var code = HQSCare.Domain.Entities.Unit.NormalizeCode(request.Code);
        var codeMatch = await repository.GetByCodeAsync(code, cancellationToken);
        if (codeMatch is not null)
        {
            return Result.Failure<CreateUnitResponseDto>(
                UnitErrors.CodeAlreadyExists(code, codeMatch.Name));
        }

        var nameMatch = await repository.GetByNameAsync(request.Name.Trim(), ct: cancellationToken);
        if (nameMatch is not null)
        {
            return Result.Failure<CreateUnitResponseDto>(
                UnitErrors.NameAlreadyExists(nameMatch.Name, nameMatch.Code));
        }

        var unit = HQSCare.Domain.Entities.Unit.Create(code, request.Name, request.Description);
        var history = ChangeHistory.Create(
            entityType: nameof(HQSCare.Domain.Entities.Unit),
            entityId: unit.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: JsonSerializer.Serialize(new
            {
                unit.Code, unit.Name, unit.Description, Status = unit.Status.ToString()
            }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow());
        await repository.AddAsync(unit, cancellationToken);
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success(new CreateUnitResponseDto(unit.Id));
    }
}

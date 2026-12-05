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
    : IRequestHandler<CreateUnitCommand, Result<CreateUnitResponseDto>>,
      IRequestHandler<CreateUnitByNameCommand, Result<CreateUnitResponseDto>>
{
    public Task<Result<CreateUnitResponseDto>> Handle(
        CreateUnitCommand request, CancellationToken cancellationToken) =>
        CreateAsync(request.Name, request.Description, request.Code, cancellationToken);

    public Task<Result<CreateUnitResponseDto>> Handle(
        CreateUnitByNameCommand request, CancellationToken cancellationToken) =>
        CreateAsync(request.Name, request.Description, suppliedCode: null, cancellationToken);

    private async Task<Result<CreateUnitResponseDto>> CreateAsync(
        string name, string? description, string? suppliedCode, CancellationToken cancellationToken)
    {
        var code = HQSCare.Domain.Entities.Unit.NormalizeCode(suppliedCode ?? $"UNIT_{Guid.NewGuid():N}");
        if (suppliedCode is not null)
        {
            var codeMatch = await repository.GetByCodeAsync(code, cancellationToken);
            if (codeMatch is not null)
            {
                return Result.Failure<CreateUnitResponseDto>(
                    UnitErrors.CodeAlreadyExists(code, codeMatch.Name));
            }
        }

        var nameMatch = await repository.GetByNameAsync(name.Trim(), ct: cancellationToken);
        if (nameMatch is not null)
        {
            return Result.Failure<CreateUnitResponseDto>(
                UnitErrors.NameAlreadyExists(nameMatch.Name, suppliedCode is null ? null : nameMatch.Code));
        }

        var unit = HQSCare.Domain.Entities.Unit.Create(code, name, description);
        var history = ChangeHistory.Create(
            entityType: nameof(HQSCare.Domain.Entities.Unit),
            entityId: unit.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: JsonSerializer.Serialize(new
            {
                unit.Code,
                unit.Name,
                unit.Description,
                Status = unit.Status.ToString()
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

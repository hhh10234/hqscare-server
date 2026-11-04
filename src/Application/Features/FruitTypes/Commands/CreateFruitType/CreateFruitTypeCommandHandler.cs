using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.FruitTypes.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;

internal sealed class CreateFruitTypeCommandHandler(
    IFruitTypeRepository repository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock)
    : IRequestHandler<CreateFruitTypeCommand, Result<CreateFruitTypeResponseDto>>
{
    public async Task<Result<CreateFruitTypeResponseDto>> Handle(
        CreateFruitTypeCommand request, CancellationToken cancellationToken)
    {
        var code = FruitType.NormalizeCode(request.Code);
        var codeMatch = await repository.GetByCodeAsync(code, cancellationToken);
        if (codeMatch is not null)
        {
            return Result.Failure<CreateFruitTypeResponseDto>(
                FruitTypeErrors.CodeAlreadyExists(code, codeMatch.Name));
        }

        var nameMatch = await repository.GetByNameAsync(request.Name.Trim(), ct: cancellationToken);
        if (nameMatch is not null)
        {
            return Result.Failure<CreateFruitTypeResponseDto>(
                FruitTypeErrors.NameAlreadyExists(nameMatch.Name, nameMatch.Code));
        }

        var fruitType = FruitType.Create(code, request.Name, request.Description);
        var history = ChangeHistory.Create(
            entityType: nameof(FruitType),
            entityId: fruitType.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: JsonSerializer.Serialize(new
            {
                fruitType.Code, fruitType.Name, fruitType.Description, Status = fruitType.Status.ToString()
            }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow());
        await repository.AddAsync(fruitType, cancellationToken);
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success(new CreateFruitTypeResponseDto(fruitType.Id));
    }
}

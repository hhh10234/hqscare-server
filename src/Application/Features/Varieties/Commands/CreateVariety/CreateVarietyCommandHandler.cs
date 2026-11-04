using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Varieties.Commands.CreateVariety;

internal sealed class CreateVarietyCommandHandler(
    IVarietyRepository repository,
    IFruitTypeQueries fruitTypeQueries,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock)
    : IRequestHandler<CreateVarietyCommand, Result<CreateVarietyResponseDto>>
{
    public async Task<Result<CreateVarietyResponseDto>> Handle(
        CreateVarietyCommand request, CancellationToken cancellationToken)
    {
        var parent = await fruitTypeQueries.GetByIdAsync(request.FruitTypeId, cancellationToken);
        if (parent is null)
        {
            return Result.Failure<CreateVarietyResponseDto>(FruitTypeErrors.NotFound(request.FruitTypeId));
        }

        var code = Variety.NormalizeCode(request.Code);
        var codeMatch = await repository.GetByCodeAsync(request.FruitTypeId, code, cancellationToken);
        if (codeMatch is not null)
        {
            return Result.Failure<CreateVarietyResponseDto>(
                VarietyErrors.CodeAlreadyExists(code, codeMatch.Name));
        }

        var nameMatch = await repository.GetByNameAsync(
            request.FruitTypeId, request.Name.Trim(), ct: cancellationToken);
        if (nameMatch is not null)
        {
            return Result.Failure<CreateVarietyResponseDto>(
                VarietyErrors.NameAlreadyExists(nameMatch.Name, nameMatch.Code));
        }

        var variety = Variety.Create(request.FruitTypeId, code, request.Name, request.Description);
        var history = ChangeHistory.Create(
            entityType: nameof(Variety),
            entityId: variety.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: JsonSerializer.Serialize(new
            {
                variety.FruitTypeId, variety.Code, variety.Name, variety.Description, Status = variety.Status.ToString()
            }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow());
        await repository.AddAsync(variety, cancellationToken);
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success(new CreateVarietyResponseDto(variety.Id));
    }
}

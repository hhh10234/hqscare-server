using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Models;
#endif
using HQSCare.Application.Features.FruitTypes.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;

internal sealed class CreateFruitTypeCommandHandler(
#if NAME_KEY_DROP
    IFruitTypeRepository repository,
#else
    IFruitTypeLegacyCodes legacyCodes,
#endif
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock)
    : IRequestHandler<CreateFruitTypeCommand, Result<CreateFruitTypeResponseDto>>,
        IRequestHandler<CreateFruitTypeByNameCommand, Result<CreateFruitTypeResponseDto>>
{
    public Task<Result<CreateFruitTypeResponseDto>> Handle(
        CreateFruitTypeCommand request, CancellationToken cancellationToken) =>
        CreateAsync(request.Name, request.Description, cancellationToken);

    public Task<Result<CreateFruitTypeResponseDto>> Handle(
        CreateFruitTypeByNameCommand request, CancellationToken cancellationToken) =>
        CreateAsync(request.Name, request.Description, cancellationToken);

    private async Task<Result<CreateFruitTypeResponseDto>> CreateAsync(
        string name, string? description, CancellationToken cancellationToken)
    {
#if NAME_KEY_DROP
        var conflictingName = await repository.FindConflictingNameAsync(name.Trim(), null, cancellationToken);
#else
        var conflictingName = (await legacyCodes.FindByNameAsync(name.Trim(), null, cancellationToken))?.Name;
#endif
        if (conflictingName is not null)
        {
            return Result.Failure<CreateFruitTypeResponseDto>(FruitTypeErrors.NameAlreadyExists(conflictingName));
        }

#if !NAME_KEY_DROP
        var code = LegacyCatalogCode.Normalize($"FRUIT_{Guid.NewGuid():N}");
#endif
        var fruitType = FruitType.Create(name, description);
        var history = ChangeHistory.Create(
            entityType: nameof(FruitType),
            entityId: fruitType.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: JsonSerializer.Serialize(new
            {
#if !NAME_KEY_DROP
                Code = code,
#endif
                fruitType.Name,
                fruitType.Description,
                Status = fruitType.Status.ToString()
            }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow());
#if NAME_KEY_DROP
        await repository.AddAsync(fruitType, cancellationToken);
#else
        await legacyCodes.AddAsync(fruitType, code, discloseCodeOnNameConflict: false, cancellationToken);
#endif
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success(new CreateFruitTypeResponseDto(fruitType.Id));
    }
}

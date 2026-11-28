using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;

internal sealed class CreateFruitTypeCommandHandler(
    IFruitTypeLegacyCodes legacyCodes,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock)
    : IRequestHandler<CreateFruitTypeCommand, Result<CreateFruitTypeResponseDto>>,
        IRequestHandler<CreateFruitTypeByNameCommand, Result<CreateFruitTypeResponseDto>>
{
    public Task<Result<CreateFruitTypeResponseDto>> Handle(
        CreateFruitTypeCommand request, CancellationToken cancellationToken) =>
        CreateAsync(request.Name, request.Description, request.Code, cancellationToken);

    public Task<Result<CreateFruitTypeResponseDto>> Handle(
        CreateFruitTypeByNameCommand request, CancellationToken cancellationToken) =>
        CreateAsync(request.Name, request.Description, null, cancellationToken);

    private async Task<Result<CreateFruitTypeResponseDto>> CreateAsync(
        string name, string? description, string? suppliedCode, CancellationToken cancellationToken)
    {
        var code = LegacyCatalogCode.Normalize(suppliedCode ?? $"FRUIT_{Guid.NewGuid():N}");
        if (suppliedCode is not null)
        {
            var existingName = await legacyCodes.FindNameByCodeAsync(code, cancellationToken);
            if (existingName is not null)
            {
                return Result.Failure<CreateFruitTypeResponseDto>(
                    FruitTypeErrors.CodeAlreadyExists(code, existingName));
            }
        }

        var nameMatch = await legacyCodes.FindByNameAsync(name.Trim(), null, cancellationToken);
        if (nameMatch is not null)
        {
            return Result.Failure<CreateFruitTypeResponseDto>(
                FruitTypeErrors.NameAlreadyExists(nameMatch.Name, suppliedCode is null ? null : nameMatch.Code));
        }

        var fruitType = FruitType.Create(name, description);
        var history = ChangeHistory.Create(
            entityType: nameof(FruitType),
            entityId: fruitType.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: JsonSerializer.Serialize(new
            {
                Code = code,
                fruitType.Name,
                fruitType.Description,
                Status = fruitType.Status.ToString()
            }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow());
        await legacyCodes.AddAsync(fruitType, code, discloseCodeOnNameConflict: suppliedCode is not null, cancellationToken);
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success(new CreateFruitTypeResponseDto(fruitType.Id));
    }
}

using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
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
    IVarietyLegacyCodes legacyCodes,
    IFruitTypeQueries fruitTypeQueries,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock)
    : IRequestHandler<CreateVarietyCommand, Result<CreateVarietyResponseDto>>,
        IRequestHandler<CreateVarietyByNameCommand, Result<CreateVarietyResponseDto>>
{
    public Task<Result<CreateVarietyResponseDto>> Handle(
        CreateVarietyCommand request, CancellationToken cancellationToken) =>
        CreateAsync(request.FruitTypeId, request.Name, request.Description, request.Code, cancellationToken);

    public Task<Result<CreateVarietyResponseDto>> Handle(
        CreateVarietyByNameCommand request, CancellationToken cancellationToken) =>
        CreateAsync(request.FruitTypeId, request.Name, request.Description, null, cancellationToken);

    private async Task<Result<CreateVarietyResponseDto>> CreateAsync(
        Guid fruitTypeId, string name, string? description, string? suppliedCode, CancellationToken cancellationToken)
    {
        var parent = await fruitTypeQueries.GetByIdAsync(fruitTypeId, cancellationToken);
        if (parent is null)
        {
            return Result.Failure<CreateVarietyResponseDto>(FruitTypeErrors.NotFound(fruitTypeId));
        }

        var code = LegacyCatalogCode.Normalize(suppliedCode ?? $"VARIETY_{Guid.NewGuid():N}");
        if (suppliedCode is not null)
        {
            var existingName = await legacyCodes.FindNameByCodeAsync(fruitTypeId, code, cancellationToken);
            if (existingName is not null)
            {
                return Result.Failure<CreateVarietyResponseDto>(VarietyErrors.CodeAlreadyExists(code, existingName));
            }
        }

        var nameMatch = await legacyCodes.FindByNameAsync(fruitTypeId, name.Trim(), excludedId: null, cancellationToken);
        if (nameMatch is not null)
        {
            return Result.Failure<CreateVarietyResponseDto>(
                VarietyErrors.NameAlreadyExists(nameMatch.Name, suppliedCode is null ? null : nameMatch.Code));
        }

        var variety = Variety.Create(fruitTypeId, name, description);
        var history = ChangeHistory.Create(
            entityType: nameof(Variety),
            entityId: variety.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: JsonSerializer.Serialize(new
            {
                variety.FruitTypeId,
                Code = code,
                variety.Name,
                variety.Description,
                Status = variety.Status.ToString()
            }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow());
        await legacyCodes.AddAsync(variety, code, discloseCodeOnConflict: suppliedCode is not null, cancellationToken);
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success(new CreateVarietyResponseDto(variety.Id));
    }
}

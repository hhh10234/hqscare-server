using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Models;
#endif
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
#if NAME_KEY_DROP
    IVarietyRepository repository,
#else
    IVarietyLegacyCodes legacyCodes,
#endif
    IFruitTypeQueries fruitTypeQueries,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock)
    : IRequestHandler<CreateVarietyCommand, Result<CreateVarietyResponseDto>>,
        IRequestHandler<CreateVarietyByNameCommand, Result<CreateVarietyResponseDto>>
{
    public Task<Result<CreateVarietyResponseDto>> Handle(
        CreateVarietyCommand request, CancellationToken cancellationToken) =>
        CreateAsync(request.FruitTypeId, request.Name, request.Description, cancellationToken);

    public Task<Result<CreateVarietyResponseDto>> Handle(
        CreateVarietyByNameCommand request, CancellationToken cancellationToken) =>
        CreateAsync(request.FruitTypeId, request.Name, request.Description, cancellationToken);

    private async Task<Result<CreateVarietyResponseDto>> CreateAsync(
        Guid fruitTypeId, string name, string? description, CancellationToken cancellationToken)
    {
        var parent = await fruitTypeQueries.GetByIdAsync(fruitTypeId, cancellationToken);
        if (parent is null)
        {
            return Result.Failure<CreateVarietyResponseDto>(FruitTypeErrors.NotFound(fruitTypeId));
        }

#if NAME_KEY_DROP
        var conflictingName = await repository.FindConflictingNameAsync(fruitTypeId, name.Trim(), null, cancellationToken);
#else
        var conflictingName = (await legacyCodes.FindByNameAsync(fruitTypeId, name.Trim(), null, cancellationToken))?.Name;
#endif
        if (conflictingName is not null)
        {
            return Result.Failure<CreateVarietyResponseDto>(VarietyErrors.NameAlreadyExists(conflictingName));
        }

#if !NAME_KEY_DROP
        var code = LegacyCatalogCode.Normalize($"VARIETY_{Guid.NewGuid():N}");
#endif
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
#if !NAME_KEY_DROP
                Code = code,
#endif
                variety.Name,
                variety.Description,
                Status = variety.Status.ToString()
            }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow());
#if NAME_KEY_DROP
        await repository.AddAsync(variety, cancellationToken);
#else
        await legacyCodes.AddAsync(variety, code, discloseCodeOnConflict: false, cancellationToken);
#endif
        await historyRepository.AddAsync(history, cancellationToken);
        return Result.Success(new CreateVarietyResponseDto(variety.Id));
    }
}

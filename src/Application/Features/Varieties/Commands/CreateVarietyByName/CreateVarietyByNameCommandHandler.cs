using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Features.Varieties.Common;
using HQSCare.Application.Features.Varieties.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Varieties.Commands.CreateVarietyByName;

internal sealed class CreateVarietyByNameCommandHandler(
#if NAME_KEY_DROP
    IVarietyRepository repository,
#else
    IVarietyLegacyCodes legacyCodes,
#endif
    IFruitTypeQueries fruitTypeQueries,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock)
    : IRequestHandler<CreateVarietyByNameCommand, Result<CreateVarietyResponse>>
{
    public Task<Result<CreateVarietyResponse>> Handle(
        CreateVarietyByNameCommand request, CancellationToken cancellationToken) =>
        VarietyCreationHelper.CreateAsync(
#if NAME_KEY_DROP
            repository,
#else
            legacyCodes,
#endif
            fruitTypeQueries,
            historyRepository,
            currentUser,
            clock,
            request.FruitTypeId,
            request.Name,
            request.Description,
            cancellationToken);
}

using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.FruitTypes.Common;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.FruitTypes.Commands.CreateFruitTypeByName;

internal sealed class CreateFruitTypeByNameCommandHandler(
#if NAME_KEY_DROP
    IFruitTypeRepository repository,
#else
    IFruitTypeLegacyCodes legacyCodes,
#endif
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock)
    : IRequestHandler<CreateFruitTypeByNameCommand, Result<CreateFruitTypeResponse>>
{
    public Task<Result<CreateFruitTypeResponse>> Handle(
        CreateFruitTypeByNameCommand request, CancellationToken cancellationToken) =>
        FruitTypeCreationHelper.CreateAsync(
#if NAME_KEY_DROP
            repository,
#else
            legacyCodes,
#endif
            historyRepository,
            currentUser,
            clock,
            request.Name,
            request.Description,
            cancellationToken);
}

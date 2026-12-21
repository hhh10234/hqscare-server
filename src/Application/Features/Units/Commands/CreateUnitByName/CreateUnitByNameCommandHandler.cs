using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Application.Features.Units.Common;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Units.Commands.CreateUnitByName;

internal sealed class CreateUnitByNameCommandHandler(
    IUnitRepository repository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    TimeProvider clock,
    IProductUnitCatalog? catalog = null)
    : IRequestHandler<CreateUnitByNameCommand, Result<CreateUnitResponse>>
{
    public Task<Result<CreateUnitResponse>> Handle(
        CreateUnitByNameCommand request, CancellationToken cancellationToken) =>
        UnitCreationHelper.CreateAsync(
            repository,
            historyRepository,
            currentUser,
            clock,
            request.Name,
            request.Description,
            suppliedCode: null,
            request.InputProductLinks,
            catalog,
            cancellationToken);
}

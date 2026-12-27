using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Operations.Queries.ReadSeasonOperation;

internal sealed class ReadSeasonOperationQueryHandler(ISeasonOperations operations)
    : IRequestHandler<ReadSeasonOperationQuery, Result<SeasonWorkspace>>
{
    public Task<Result<SeasonWorkspace>> Handle(ReadSeasonOperationQuery request, CancellationToken ct) =>
        operations.ReadAsync(request.CropSeasonId, ct);
}

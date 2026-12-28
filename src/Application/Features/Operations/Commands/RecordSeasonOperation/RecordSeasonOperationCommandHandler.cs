using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Operations.Commands.RecordSeasonOperation;

internal sealed class RecordSeasonOperationCommandHandler(ISeasonOperations operations)
    : IRequestHandler<RecordSeasonOperationCommand, Result<OperationReceipt>>
{
    public Task<Result<OperationReceipt>> Handle(RecordSeasonOperationCommand request, CancellationToken ct) =>
        operations.RecordAsync(request.CropSeasonId, request.Input, ct);
}

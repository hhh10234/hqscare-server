using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.SupplyRequests.Common;

// Shared checks for post-publish commands, run under the contract lock: request exists, contract still Open, token current.
// The request status itself is checked by the domain (Draft -> InvalidStatusTransition, Closed -> AlreadyClosed).
internal static class SupplyRequestPublishedGuard
{
    public static async Task<Result<OrchardSupplyRequest>> LoadAsync(IOrchardSupplyRequestRepository requests,
        IOutputContractRepository contracts, Guid requestId, byte[] rowVersion, CancellationToken ct)
    {
        var request = await requests.GetWithDetailsByIdAsync(requestId, ct);
        var contract = request is null ? null : await contracts.GetByIdAsync(request.OutputContractId, ct);
        if (request is null || contract is null)
        {
            return Result.Failure<OrchardSupplyRequest>(OrchardSupplyRequestErrors.NotFound(requestId));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<OrchardSupplyRequest>(OutputContract.NotOpenError(contract.Status));
        }
        return request.RowVersion.SequenceEqual(rowVersion)
            ? Result.Success(request)
            : Result.Failure<OrchardSupplyRequest>(CommonErrors.ConcurrencyConflict);
    }
}

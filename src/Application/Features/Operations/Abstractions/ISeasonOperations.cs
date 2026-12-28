using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Operations;

public interface ISeasonOperations
{
    Task<Result<SeasonWorkspace>> ReadAsync(Guid seasonId, CancellationToken ct);
    Task<Result<OperationReceipt>> RecordAsync(Guid seasonId, OperationInput input, CancellationToken ct);
}

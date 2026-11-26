using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Infrastructure.Persistence.Services;

internal static class ContractLockResult
{
    public static Result Classify(int status, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return status switch
        {
            >= 0 => Result.Success(),
            -1 or -3 => Result.Failure(CommonErrors.ConcurrencyConflict),
            -2 => throw new OperationCanceledException("The contract lock request was canceled.", ct),
            _ => throw new InvalidOperationException("The contract lock request failed unexpectedly.")
        };
    }
}

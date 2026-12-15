using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.WorkerPortal.Common;

public static class WorkerInvitationCapabilityEvaluator
{
    private const int _expectedLength = 43;
    private const int _expectedByteLength = 32;

    public static Result<byte[]> EvaluateTokenShape(string? rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken) || rawToken.Length != _expectedLength)
        {
            return Result.Failure<byte[]>(WorkerPortalErrors.InvitationRejected);
        }

        foreach (var ch in rawToken)
        {
            var isValidChar = ch is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_';
            if (!isValidChar)
            {
                return Result.Failure<byte[]>(WorkerPortalErrors.InvitationRejected);
            }
        }

        try
        {
            var base64 = string.Concat(rawToken.Replace('-', '+').Replace('_', '/'), "=");
            var decoded = Convert.FromBase64String(base64);
            if (decoded.Length != _expectedByteLength)
            {
                return Result.Failure<byte[]>(WorkerPortalErrors.InvitationRejected);
            }

            var canonicalRecoded = Convert.ToBase64String(decoded).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            if (!string.Equals(canonicalRecoded, rawToken, StringComparison.Ordinal))
            {
                return Result.Failure<byte[]>(WorkerPortalErrors.InvitationRejected);
            }

            return Result.Success(decoded);
        }
        catch (FormatException)
        {
            return Result.Failure<byte[]>(WorkerPortalErrors.InvitationRejected);
        }
    }
}

using System.Security.Cryptography;
using System.Text;

namespace HQSCare.Application.Features.InputCoordination;

public static class InputCoordinationVersion
{
    // Opaque snapshot token over existing audit state; this is not a SQL rowversion column.
    public static byte[] Create(Guid id, int auditRevision, DateTimeOffset createdAt, DateTimeOffset? modifiedAt) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(FormattableString.Invariant(
            $"{id:N}|{auditRevision}|{createdAt.UtcTicks}|{modifiedAt?.UtcTicks}")))[..8];
}

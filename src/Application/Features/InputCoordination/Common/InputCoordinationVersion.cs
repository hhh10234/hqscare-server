using System.Security.Cryptography;
using System.Text;
using HQSCare.Domain.Common;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.InputCoordination.Common;

public static class InputCoordinationVersion
{
    // Opaque snapshot token over existing audit state; this is not a SQL rowversion column.
    public static byte[] Create(Guid id, int auditRevision, DateTimeOffset createdAt, DateTimeOffset? modifiedAt) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(FormattableString.Invariant(
            $"{id:N}|{auditRevision}|{createdAt.UtcTicks}|{modifiedAt?.UtcTicks}")))[..8];

    public static bool Matches(byte[] actual, byte[]? expected) =>
        expected is not null && actual.SequenceEqual(expected);

    public static async Task<bool> MatchesSnapshotAsync(
        IInputCoordinationRepository repository,
        BaseAuditableEntity entity,
        byte[]? expected,
        CancellationToken ct)
    {
        var revision = await repository.GetAuditRevisionAsync(entity.GetType().Name, entity.Id, ct);
        return Matches(Create(entity.Id, revision, entity.CreatedAt, entity.ModifiedAt), expected);
    }
}

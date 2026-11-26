using HQSCare.Application.Common.Interfaces;

namespace HQSCare.Infrastructure.Storage;

internal static class StagedUploadRecoveryPolicy
{
    public static bool OwnsKey(string prefix, string key) => !string.IsNullOrWhiteSpace(prefix) &&
        key.StartsWith(prefix, StringComparison.Ordinal) && key.Length == prefix.Length + 32 &&
        Guid.TryParseExact(key[prefix.Length..], "N", out var suffix) && suffix != Guid.Empty;

    public static bool Matches(ContractFileMetadata? metadata, string key, long length, string type, string? persistedETag) =>
        metadata is not null && metadata.ObjectKey == key && metadata.Length == length && length is > 0 and <= 10_000_000 &&
        string.Equals(metadata.ContentType, type, StringComparison.OrdinalIgnoreCase) &&
        metadata.ETag.Length >= 3 && metadata.ETag[0] == '"' && metadata.ETag[^1] == '"' &&
        (persistedETag is null || persistedETag == metadata.ETag);
}

using System.Text;
using HQSCare.Infrastructure.Persistence.NameKeys;

namespace HQSCare.Infrastructure.Persistence;

internal static class NormalizedNameKey
{
    private static readonly UnicodeEncoding StrictUtf16LittleEndian = new(
        bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);

    public static byte[] Encode(string name)
    {
        var normalized = UnicodeNameV1.Canonicalize(name);
        var key = new byte[StrictUtf16LittleEndian.GetByteCount(normalized) + 1];
        StrictUtf16LittleEndian.GetBytes(normalized.AsSpan(), key.AsSpan(0, key.Length - 1));
        // A nonzero terminator keeps SQL binary padding from equating distinct zero suffixes.
        key[^1] = 0x01;
        return key;
    }
}

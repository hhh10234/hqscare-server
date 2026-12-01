using System.Buffers.Binary;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Common.Helpers;

internal static class PhotoBinaryHeaderHelper
{
    public const int MagicPrefixBytes = 12;
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static string NormalizeFileName(string rawFileName)
    {
        var name = Path.GetFileName(string.IsNullOrWhiteSpace(rawFileName) ? "photo.bin" : rawFileName.Trim());
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "photo.bin";
        }

        return name.Length > Attachment.MaxFileNameLength
            ? name[..Attachment.MaxFileNameLength]
            : name;
    }

    public static bool HasValidImageMagicHeader(byte[] prefix)
    {
        if (prefix.Length < 4)
        {
            return false;
        }

        if (prefix[0] == 0xFF && prefix[1] == 0xD8 && prefix[2] == 0xFF)
        {
            return true;
        }

        if (prefix.Length >= PngSignature.Length && prefix.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature))
        {
            return true;
        }

        return prefix.Length >= 12
            && prefix[0] == (byte)'R'
            && prefix[1] == (byte)'I'
            && prefix[2] == (byte)'F'
            && prefix[3] == (byte)'F'
            && prefix[8] == (byte)'W'
            && prefix[9] == (byte)'E'
            && prefix[10] == (byte)'B'
            && prefix[11] == (byte)'P';
    }

    public static (int Width, int Height) TryReadImageDimensionsFromHeader(MemoryStream content, string contentType)
    {
        ReadOnlySpan<byte> data;
        if (content.TryGetBuffer(out var segment) && segment.Array is not null)
        {
            data = segment.AsSpan();
        }
        else
        {
            var originalPosition = content.Position;
            try
            {
                content.Position = 0;
                var bytesToRead = (int)Math.Min(content.Length, 512L * 1024);
                var buffer = new byte[bytesToRead];
                var readTotal = 0;
                while (readTotal < bytesToRead)
                {
                    var read = content.Read(buffer, readTotal, bytesToRead - readTotal);
                    if (read <= 0)
                    {
                        break;
                    }

                    readTotal += read;
                }

                data = buffer.AsSpan(0, readTotal);
            }
            finally
            {
                content.Position = originalPosition;
            }
        }

        return contentType switch
        {
            "image/png" => TryReadPngDimensions(data),
            "image/jpeg" => TryReadJpegDimensions(data),
            "image/webp" => TryReadWebpDimensions(data),
            _ => (0, 0)
        };
    }

    private static (int Width, int Height) TryReadPngDimensions(ReadOnlySpan<byte> data)
    {
        if (data.Length < 24 ||
            !data[..8].SequenceEqual(PngSignature) ||
            data[12] != (byte)'I' ||
            data[13] != (byte)'H' ||
            data[14] != (byte)'D' ||
            data[15] != (byte)'R')
        {
            return (0, 0);
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(data.Slice(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(data.Slice(20, 4));
        return width > 0 && height > 0 ? (width, height) : (0, 0);
    }

    private static (int Width, int Height) TryReadJpegDimensions(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
        {
            return (0, 0);
        }

        var offset = 2;
        while (offset + 1 < data.Length)
        {
            while (offset < data.Length && data[offset] != 0xFF)
            {
                offset++;
            }

            while (offset < data.Length && data[offset] == 0xFF)
            {
                offset++;
            }

            if (offset >= data.Length)
            {
                break;
            }

            var marker = data[offset++];
            if (marker is 0x01 or (>= 0xD0 and <= 0xD9))
            {
                continue;
            }

            if (offset + 2 > data.Length)
            {
                break;
            }

            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset, 2));
            if (segmentLength < 2 || offset + segmentLength > data.Length)
            {
                break;
            }

            var isStartOfFrame = marker is (>= 0xC0 and <= 0xC3)
                or (>= 0xC5 and <= 0xC7)
                or (>= 0xC9 and <= 0xCB)
                or (>= 0xCD and <= 0xCF);
            if (isStartOfFrame && segmentLength >= 7)
            {
                var height = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset + 3, 2));
                var width = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset + 5, 2));
                return width > 0 && height > 0 ? (width, height) : (0, 0);
            }

            offset += segmentLength;
        }

        return (0, 0);
    }

    private static (int Width, int Height) TryReadWebpDimensions(ReadOnlySpan<byte> data)
    {
        if (data.Length < 30 ||
            data[0] != (byte)'R' ||
            data[1] != (byte)'I' ||
            data[2] != (byte)'F' ||
            data[3] != (byte)'F' ||
            data[8] != (byte)'W' ||
            data[9] != (byte)'E' ||
            data[10] != (byte)'B' ||
            data[11] != (byte)'P')
        {
            return (0, 0);
        }

        var chunkId = data.Slice(12, 4);
        if (chunkId.SequenceEqual("VP8X"u8) && data.Length >= 30)
        {
            var width = 1 + (data[24] | (data[25] << 8) | (data[26] << 16));
            var height = 1 + (data[27] | (data[28] << 8) | (data[29] << 16));
            return (width, height);
        }

        if (chunkId.SequenceEqual("VP8 "u8) && data.Length >= 30 && data[23] == 0x9D && data[24] == 0x01 && data[25] == 0x2A)
        {
            var width = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(26, 2)) & 0x3FFF;
            var height = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(28, 2)) & 0x3FFF;
            return (width, height);
        }

        if (chunkId.SequenceEqual("VP8L"u8) && data.Length >= 25 && data[20] == 0x2F)
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(21, 4));
            var width = (int)(bits & 0x3FFF) + 1;
            var height = (int)((bits >> 14) & 0x3FFF) + 1;
            return (width, height);
        }

        return (0, 0);
    }
}

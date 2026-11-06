using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using HQSCare.Application.Features.Plants.Commands.RegisterPlants;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants;

public static partial class PlantRegistrationSnapshotHelper
{
    public const string VersionTag = "uc037-registration-v1";
    public const int ExpectedTokenLength = 43;
    public const int ExpectedDigestByteLength = 32;

    [GeneratedRegex("^[A-Za-z0-9_-]{43}$", RegexOptions.Compiled)]
    private static partial Regex TokenFormatRegex();

    public static bool IsValidTokenFormat(string? token)
    {
        if (string.IsNullOrEmpty(token) || token.Length != ExpectedTokenLength)
        {
            return false;
        }

        if (!TokenFormatRegex().IsMatch(token))
        {
            return false;
        }

        try
        {
            var padded = token.Replace('-', '+').Replace('_', '/') + "=";
            var bytes = Convert.FromBase64String(padded);
            return bytes.Length == ExpectedDigestByteLength;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public static string ComputeToken(
        Guid orchardId,
        RegisterPlantsRegistrationMode mode,
        Guid? zoneId,
        Guid? rowId,
        Guid varietyId,
        DateOnly plantingDate,
        PlantLifecycleStatus initialStatus,
        DateOnly statusEffectiveDate,
        string? statusReason,
        string? notes,
        IEnumerable<PositionPlantClassificationDto> positions)
    {
        var canonicalJsonBytes = GenerateCanonicalJsonBytes(
            orchardId,
            mode,
            zoneId,
            rowId,
            varietyId,
            plantingDate,
            initialStatus,
            statusEffectiveDate,
            statusReason,
            notes,
            positions);

        var digest = SHA256.HashData(canonicalJsonBytes);
        return ToUnpaddedBase64Url(digest);
    }

    public static byte[] GenerateCanonicalJsonBytes(
        Guid orchardId,
        RegisterPlantsRegistrationMode mode,
        Guid? zoneId,
        Guid? rowId,
        Guid varietyId,
        DateOnly plantingDate,
        PlantLifecycleStatus initialStatus,
        DateOnly statusEffectiveDate,
        string? statusReason,
        string? notes,
        IEnumerable<PositionPlantClassificationDto> positions)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
        {
            writer.WriteStartObject();

            writer.WriteString("version", VersionTag);
            writer.WriteString("orchardId", orchardId.ToString("N"));
            writer.WriteString("mode", mode.ToString());

            if (mode == RegisterPlantsRegistrationMode.SelectedPositions || !zoneId.HasValue || !rowId.HasValue)
            {
                writer.WriteNull("rowTarget");
            }
            else
            {
                writer.WriteStartObject("rowTarget");
                writer.WriteString("zoneId", zoneId.Value.ToString("N"));
                writer.WriteString("rowId", rowId.Value.ToString("N"));
                writer.WriteEndObject();
            }

            writer.WriteString("varietyId", varietyId.ToString("N"));
            writer.WriteString("plantingDate", plantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            writer.WriteNumber("initialStatus", (int)initialStatus);
            writer.WriteString("statusEffectiveDate", statusEffectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

            var normalizedReason = NormalizeString(statusReason);
            if (normalizedReason is null)
            {
                writer.WriteNull("statusReason");
            }
            else
            {
                writer.WriteString("statusReason", normalizedReason);
            }

            var normalizedNotes = NormalizeString(notes);
            if (normalizedNotes is null)
            {
                writer.WriteNull("notes");
            }
            else
            {
                writer.WriteString("notes", normalizedNotes);
            }

            writer.WriteStartArray("positions");
            foreach (var pos in positions.OrderBy(p => p.PositionId))
            {
                writer.WriteStartObject();
                writer.WriteString("positionId", pos.PositionId.ToString("N"));
                writer.WriteBoolean("isOccupied", pos.IsOccupied);

                if (pos.ActivePlantId.HasValue)
                {
                    writer.WriteString("activePlantId", pos.ActivePlantId.Value.ToString("N"));
                }
                else
                {
                    writer.WriteNull("activePlantId");
                }

                if (pos.ActivePlantRowVersion is not null && pos.ActivePlantRowVersion.Length > 0)
                {
                    writer.WriteString("activePlantRowVersion", Convert.ToBase64String(pos.ActivePlantRowVersion));
                }
                else
                {
                    writer.WriteNull("activePlantRowVersion");
                }

                writer.WriteBoolean("hasAnyHistory", pos.HasAnyHistory);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    private static string? NormalizeString(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim();
    }

    private static string ToUnpaddedBase64Url(byte[] bytes)
    {
        var base64 = Convert.ToBase64String(bytes);
        return base64
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }
}

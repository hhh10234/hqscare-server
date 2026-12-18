using System.Text;
using System.Text.Json;

namespace HQSCare.Application.Features.WorkerPortal.Common;

public enum RawCompletionValidationDefectKind
{
    DuplicateJsonProperty = 1,
    EmptyPhotoGuid = 2,
    DuplicatePhotoGuid = 3,
    SchemaOrTypeMismatch = 4,
    MalformedJson = 5,
    InvalidTextSurrogate = 6
}

public sealed record RawCompletionPayloadValidationReport(
    bool IsValid,
    IReadOnlyList<RawCompletionValidationDefectKind> Defects);

public static class RawCompletionPayloadValidator
{
    private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static RawCompletionPayloadValidationReport ValidateRawJson(string? rawJson)
    {
        if (rawJson is null)
        {
            return new RawCompletionPayloadValidationReport(true, []);
        }

        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return new RawCompletionPayloadValidationReport(false, [RawCompletionValidationDefectKind.MalformedJson]);
        }

        var defects = new HashSet<RawCompletionValidationDefectKind>();
        try
        {
            var utf8 = _strictUtf8.GetBytes(rawJson);
            var reader = new Utf8JsonReader(utf8, new JsonReaderOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });

            if (!reader.Read())
            {
                defects.Add(RawCompletionValidationDefectKind.MalformedJson);
            }
            else if (reader.TokenType != JsonTokenType.Null)
            {
                if (reader.TokenType != JsonTokenType.StartObject)
                {
                    defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
                }
                else
                {
                    ValidatePayloadObject(ref reader, defects);
                }
            }

            if (reader.Read())
            {
                defects.Add(RawCompletionValidationDefectKind.MalformedJson);
            }
        }
        catch (JsonException)
        {
            defects.Add(RawCompletionValidationDefectKind.MalformedJson);
        }
        catch (EncoderFallbackException)
        {
            defects.Add(RawCompletionValidationDefectKind.InvalidTextSurrogate);
        }
        catch (InvalidOperationException)
        {
            defects.Add(RawCompletionValidationDefectKind.InvalidTextSurrogate);
        }

        return new RawCompletionPayloadValidationReport(defects.Count == 0, [.. defects]);
    }

    private static void ValidatePayloadObject(
        ref Utf8JsonReader reader,
        HashSet<RawCompletionValidationDefectKind> defects)
    {
        var seenProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (!seenProperties.Contains("Current") || !seenProperties.Contains("History"))
                {
                    defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
                }

                return;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                defects.Add(RawCompletionValidationDefectKind.MalformedJson);
                return;
            }

            var propName = reader.GetString() ?? string.Empty;
            if (!seenProperties.Add(propName))
            {
                defects.Add(RawCompletionValidationDefectKind.DuplicateJsonProperty);
            }

            if (!reader.Read())
            {
                defects.Add(RawCompletionValidationDefectKind.MalformedJson);
                return;
            }

            if (propName == "Current")
            {
                ValidateOptionalRecord(ref reader, defects);
            }
            else if (propName == "History")
            {
                ValidateHistoryArray(ref reader, defects);
            }
            else
            {
                defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
                reader.Skip();
            }
        }
    }

    private static void ValidateHistoryArray(
        ref Utf8JsonReader reader,
        HashSet<RawCompletionValidationDefectKind> defects)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return;
        }

        if (reader.TokenType != JsonTokenType.StartArray)
        {
            defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
            reader.Skip();
            return;
        }

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                return;
            }

            if (reader.TokenType != JsonTokenType.StartObject)
            {
                defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
                reader.Skip();
            }
            else
            {
                ValidateRecordObject(ref reader, defects);
            }
        }
    }

    private static void ValidateOptionalRecord(
        ref Utf8JsonReader reader,
        HashSet<RawCompletionValidationDefectKind> defects)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return;
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
            reader.Skip();
            return;
        }

        ValidateRecordObject(ref reader, defects);
    }

    private static void ValidateRecordObject(
        ref Utf8JsonReader reader,
        HashSet<RawCompletionValidationDefectKind> defects)
    {
        var seenProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                if (!seenProperties.Contains("CompletedAt") || !seenProperties.Contains("PhotoAttachmentIds"))
                {
                    defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
                }

                return;
            }

            if (reader.TokenType != JsonTokenType.PropertyName)
            {
                defects.Add(RawCompletionValidationDefectKind.MalformedJson);
                return;
            }

            var propName = reader.GetString() ?? string.Empty;
            if (!seenProperties.Add(propName))
            {
                defects.Add(RawCompletionValidationDefectKind.DuplicateJsonProperty);
            }

            if (!reader.Read())
            {
                defects.Add(RawCompletionValidationDefectKind.MalformedJson);
                return;
            }

            switch (propName)
            {
                case "CompletedAt":
                    if (reader.TokenType != JsonTokenType.String || !reader.TryGetDateTimeOffset(out _))
                    {
                        defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
                        reader.Skip();
                    }

                    break;

                case "ReworkRequestedAt":
                    if (reader.TokenType != JsonTokenType.Null
                        && (reader.TokenType != JsonTokenType.String || !reader.TryGetDateTimeOffset(out _)))
                    {
                        defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
                        reader.Skip();
                    }

                    break;

                case "CompletedByWorkerId":
                case "ReworkRequestedByUserId":
                    if (reader.TokenType != JsonTokenType.Null
                        && (reader.TokenType != JsonTokenType.String || !reader.TryGetGuid(out _)))
                    {
                        defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
                        reader.Skip();
                    }

                    break;

                case "CompletionNotes":
                case "ReworkReason":
                    if (reader.TokenType == JsonTokenType.Null)
                    {
                        break;
                    }

                    if (reader.TokenType != JsonTokenType.String)
                    {
                        defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
                        reader.Skip();
                    }
                    else
                    {
                        var text = reader.GetString();
                        if (text is not null && WorkerCompletionTextChunker.Chunk(text).IsFailure)
                        {
                            defects.Add(RawCompletionValidationDefectKind.InvalidTextSurrogate);
                        }
                    }

                    break;

                case "PhotoAttachmentIds":
                    ValidatePhotoIdArray(ref reader, defects);
                    break;

                default:
                    defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
                    reader.Skip();
                    break;
            }
        }
    }

    private static void ValidatePhotoIdArray(
        ref Utf8JsonReader reader,
        HashSet<RawCompletionValidationDefectKind> defects)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
            reader.Skip();
            return;
        }

        var seenPhotoIds = new HashSet<Guid>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                return;
            }

            if (reader.TokenType != JsonTokenType.String || !reader.TryGetGuid(out var photoId))
            {
                defects.Add(RawCompletionValidationDefectKind.SchemaOrTypeMismatch);
                reader.Skip();
                continue;
            }

            if (photoId == Guid.Empty)
            {
                defects.Add(RawCompletionValidationDefectKind.EmptyPhotoGuid);
                continue;
            }

            if (!seenPhotoIds.Add(photoId))
            {
                defects.Add(RawCompletionValidationDefectKind.DuplicatePhotoGuid);
            }
        }
    }
}

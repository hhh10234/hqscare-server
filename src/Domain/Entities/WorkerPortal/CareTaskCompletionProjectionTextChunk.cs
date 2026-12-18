namespace HQSCare.Domain.Entities;

public sealed class CareTaskCompletionProjectionTextChunk
{
    public const int MaxTextFieldLength = 32;

    private CareTaskCompletionProjectionTextChunk()
    {
    }

    private CareTaskCompletionProjectionTextChunk(
        Guid datasetId,
        long recordOrdinal,
        string textField,
        long chunkOrdinal,
        string text)
    {
        DatasetId = datasetId;
        RecordOrdinal = recordOrdinal;
        TextField = textField;
        ChunkOrdinal = chunkOrdinal;
        Text = text;
    }

    public Guid DatasetId { get; private set; }

    public long RecordOrdinal { get; private set; }

    public string TextField { get; private set; } = string.Empty;

    public long ChunkOrdinal { get; private set; }

    public string Text { get; private set; } = string.Empty;

    public static CareTaskCompletionProjectionTextChunk Create(
        Guid datasetId,
        long recordOrdinal,
        string textField,
        long chunkOrdinal,
        string text)
    {
        if (datasetId == Guid.Empty)
        {
            throw new ArgumentException("DatasetId cannot be empty.", nameof(datasetId));
        }

        if (recordOrdinal < CareTaskCompletionProjectionRecord.CurrentRecordOrdinal
            || recordOrdinal > CareTaskCompletionDataset.MaxSafeJsonInteger)
        {
            throw new ArgumentOutOfRangeException(nameof(recordOrdinal));
        }

        if (string.IsNullOrWhiteSpace(textField) || textField.Length > MaxTextFieldLength)
        {
            throw new ArgumentException("TextField is invalid.", nameof(textField));
        }

        if (chunkOrdinal < 0 || chunkOrdinal > CareTaskCompletionDataset.MaxSafeJsonInteger)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkOrdinal));
        }

        ArgumentNullException.ThrowIfNull(text);

        return new CareTaskCompletionProjectionTextChunk(
            datasetId,
            recordOrdinal,
            textField,
            chunkOrdinal,
            text);
    }
}

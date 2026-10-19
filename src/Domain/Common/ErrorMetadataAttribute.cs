namespace HQSCare.Domain.Common;

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Method | AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
public sealed class ErrorMetadataAttribute : Attribute
{
    public string? Code { get; }
    public string Description { get; set; } = string.Empty;
    public string Conditions { get; set; } = string.Empty;
    public string Distinctions { get; set; } = string.Empty;
    public ErrorPayloadLocation Location { get; set; } = ErrorPayloadLocation.ErrorCode;
    public int DefaultHttpStatus { get; set; }

    public ErrorMetadataAttribute()
    {
    }

    public ErrorMetadataAttribute(string code)
    {
        Code = code;
    }
}

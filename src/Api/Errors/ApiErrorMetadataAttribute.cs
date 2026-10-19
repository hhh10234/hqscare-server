using HQSCare.Domain.Common;

namespace HQSCare.Api.Errors;

[AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
public sealed class ApiErrorMetadataAttribute : Attribute
{
    public string Description { get; set; } = string.Empty;
    public string Conditions { get; set; } = string.Empty;
    public string Distinctions { get; set; } = string.Empty;
    public ErrorPayloadLocation Location { get; set; } = ErrorPayloadLocation.ErrorCode;
    public int DefaultHttpStatus { get; set; } = 400;
}

using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

[AttributeUsage(AttributeTargets.Field, AllowMultiple = false, Inherited = false)]
public sealed class ValidationCodeMetadataAttribute : Attribute
{
    public string Description { get; set; } = string.Empty;
    public string Conditions { get; set; } = string.Empty;
    public string Distinctions { get; set; } = string.Empty;
    public ErrorPayloadLocation Location { get; set; } = ErrorPayloadLocation.ValidationErrorItem;
    public int DefaultHttpStatus { get; set; } = 400;
}

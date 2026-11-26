namespace HQSCare.Domain.Common;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "Standard Result pattern Error type")]
public record Error(string Code, string Description, ErrorType Type)
{
    public static readonly Error None = new(string.Empty, string.Empty, ErrorType.None);

    public static Error Validation(string code, string desc) => new(code, desc, ErrorType.Validation);
    public static Error NotFound(string code, string desc) => new(code, desc, ErrorType.NotFound);
    public static Error Conflict(string code, string desc) => new(code, desc, ErrorType.Conflict);
    public static Error Forbidden(string code, string desc) => new(code, desc, ErrorType.Forbidden);
    public static Error Failure(string code, string desc) => new(code, desc, ErrorType.Failure);
    public static Error Unauthorized(string code, string desc) => new(code, desc, ErrorType.Unauthorized);
    public static Error Unavailable(string code, string desc) => new(code, desc, ErrorType.Unavailable);
}

namespace HQSCare.Application.Common.Validation;

public sealed record ValidationErrorItem(string Field, string Code, string Message);

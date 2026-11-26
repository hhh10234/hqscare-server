using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class OrchardValidationCodes
{
    [ValidationCodeMetadata(
        Description = "Fruit type code exceeds the maximum allowed length.",
        Conditions = "The trimmed fruitType query value exceeds 50 characters.",
        Distinctions = "Field-level validation error for the orchard spatial summary query (UC-044).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FruitTypeTooLong = "Orchard.FruitType.TooLong";
}

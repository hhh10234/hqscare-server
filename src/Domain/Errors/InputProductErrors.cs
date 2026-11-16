using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class InputProductErrors
{
    public const string NotFoundCode = "InputProduct.NotFound";

    [ErrorMetadata(NotFoundCode,
        Description = "The input product was not found.",
        Conditions = "The requested input product ID does not exist in the database.",
        Distinctions = "Distinct from validation and authorization errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Input product with identifier '{id}' was not found.");

    public const string NameAlreadyExistsCode = "InputProduct.NameAlreadyExists";

    [ErrorMetadata(NameAlreadyExistsCode,
        Description = "An input product with the same name and manufacturer already exists.",
        Conditions = "Another input product, including an inactive one, has the same trimmed product name and the same manufacturer; two products without a manufacturer also collide.",
        Distinctions = "Comparison follows the database collation and the unfiltered unique index UQ_InputProducts_Name_Manufacturer; the same name with a different manufacturer is allowed.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NameAlreadyExists(string productName, string? manufacturer) =>
        Error.Conflict(NameAlreadyExistsCode, manufacturer is null
            ? $"Input product '{productName}' without a manufacturer already exists. Please enter a different name or manufacturer."
            : $"Input product '{productName}' from manufacturer '{manufacturer}' already exists. Please enter a different name or manufacturer.");

    [ErrorMetadata(
        Description = "The input product is in use and cannot be deleted.",
        Conditions = "Deleting an input product that is referenced by an input campaign item or an orchard inventory item, including a reference added while the delete is being saved.",
        Distinctions = "Retire the product instead; retiring keeps existing references and only stops new use.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InUse =
        Error.Conflict("InputProduct.InUse", "The input product is used by input campaigns or orchard inventory items and cannot be deleted. Retire it instead.");

    [ErrorMetadata(
        Description = "The input product is already inactive.",
        Conditions = "Attempting to retire an input product that is already in Inactive status.",
        Distinctions = "Catalog item lifecycle conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyInactive =
        Error.Conflict("InputProduct.AlreadyInactive", "The input product is already retired or inactive.");

    [ErrorMetadata(
        Description = "The input product is already active.",
        Conditions = "Attempting to activate an input product that is already in Active status.",
        Distinctions = "Catalog item lifecycle conflict.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AlreadyActive =
        Error.Conflict("InputProduct.AlreadyActive", "The input product is already active.");
}

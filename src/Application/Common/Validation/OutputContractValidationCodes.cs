using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Validation;

public static class OutputContractValidationCodes
{
    [ValidationCodeMetadata(Description = "Contract code is required.", Conditions = "Code is blank.", Distinctions = "Required contract identity.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ContractCodeRequired = "OutputContract.ContractCode.Required";
    [ValidationCodeMetadata(Description = "Contract code must not exceed 50 characters.", Conditions = "Code exceeds 50 characters.", Distinctions = "SQL storage boundary.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ContractCodeTooLong = "OutputContract.ContractCode.TooLong";
    [ValidationCodeMetadata(Description = "Buyer name is required.", Conditions = "Buyer is blank.", Distinctions = "Commercial contract information.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BuyerNameRequired = "OutputContract.BuyerName.Required";
    [ValidationCodeMetadata(Description = "Buyer name must not exceed 200 characters.", Conditions = "Buyer exceeds 200 characters.", Distinctions = "SQL storage boundary.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string BuyerNameTooLong = "OutputContract.BuyerName.TooLong";
    [ValidationCodeMetadata(Description = "Signing date is required.", Conditions = "Signing date is omitted or null.", Distinctions = "Calendar date, not audit timestamp.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SigningDateRequired = "OutputContract.SigningDate.Required";
    [ValidationCodeMetadata(Description = "Expiry date is required.", Conditions = "Expiry date is omitted or null.", Distinctions = "Calendar date, not audit timestamp.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ExpiryDateRequired = "OutputContract.ExpiryDate.Required";
    [ValidationCodeMetadata(Description = "Expiry date must not precede signing date.", Conditions = "Expiry is earlier than signing.", Distinctions = "Same day permitted.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ExpiryDatePrecedesSigning = "OutputContract.ExpiryDate.PrecedesSigning";
    [ValidationCodeMetadata(Description = "At least one contract item is required.", Conditions = "Items are null or empty.", Distinctions = "Create requires item rows.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ItemsRequired = "OutputContract.Items.Required";
    [ValidationCodeMetadata(Description = "Notes must not exceed 1000 characters.", Conditions = "Notes exceed 1000 characters.", Distinctions = "Optional field storage boundary.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string NotesTooLong = "OutputContract.Notes.TooLong";
    [ValidationCodeMetadata(Description = "Item field is required.", Conditions = "A required item identifier, criteria, quantity, price or date is missing.", Distinctions = "Required item data; zero price is permitted.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ItemsRequiredField = "OutputContract.Items.RequiredField";
    [ValidationCodeMetadata(Description = "Item value is outside its valid bounds.", Conditions = "Quantity, price, criteria or grade exceeds its SQL range or length.", Distinctions = "No rounding or truncation.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ItemsInvalidValue = "OutputContract.Items.InvalidValue";
    [ValidationCodeMetadata(Description = "Delivery deadline must not be in the past.", Conditions = "Item deadline precedes the current Vietnam business date.", Distinctions = "Deadline today is allowed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DeliveryDeadlineInPast = "OutputContract.DeliveryDeadline.InPast";
    [ValidationCodeMetadata(Description = "Upload row versions must match the upload identifier set.", Conditions = "Upload token keys are missing, extra, duplicated or malformed.", Distinctions = "Empty uploads require an empty token map.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string UploadRowVersionsInvalidValue = "OutputContract.UploadRowVersions.InvalidValue";
}

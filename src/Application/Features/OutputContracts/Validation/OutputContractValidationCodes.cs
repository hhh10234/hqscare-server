using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OutputContracts.Validation;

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
    [ValidationCodeMetadata(Description = "Signing date must not be in the future.", Conditions = "Signing date is after the current Vietnam business date.", Distinctions = "Checked when creating a contract and when an amendment changes the date.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SigningDateInFuture = "OutputContract.SigningDate.InFuture";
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
    [ValidationCodeMetadata(Description = "Item value is outside its valid bounds.", Conditions = "Quantity, price or criteria exceeds its SQL range or length.", Distinctions = "No rounding or truncation.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ItemsInvalidValue = "OutputContract.Items.InvalidValue";
    [ValidationCodeMetadata(Description = "Delivery deadline must not be in the past.", Conditions = "Item deadline precedes the current Vietnam business date.", Distinctions = "Deadline today is allowed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DeliveryDeadlineInPast = "OutputContract.DeliveryDeadline.InPast";
    [ValidationCodeMetadata(Description = "Delivery deadline must not be after the contract expires.", Conditions = "Item deadline is later than the expiry date.", Distinctions = "Equal dates are allowed; an amendment checks it when it changes either date.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string DeliveryDeadlineExceedsExpiry = "OutputContract.DeliveryDeadline.ExceedsExpiry";
    [ValidationCodeMetadata(Description = "The unit must measure mass.", Conditions = "A new item, or an item whose unit changes, uses a unit other than kg, quintal or tonne.", Distinctions = "Orchards deliver from harvests kept in kilograms, so another unit could never be delivered (GBR-133).", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ItemsUnitNotMass = "OutputContract.Items.UnitNotMass";
    [ValidationCodeMetadata(Description = "Upload row versions must match the upload identifier set.", Conditions = "Upload token keys are missing, extra, duplicated or malformed.", Distinctions = "Empty uploads require an empty token map.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string UploadRowVersionsInvalidValue = "OutputContract.UploadRowVersions.InvalidValue";
    [ValidationCodeMetadata(Description = "Contract row version is required.", Conditions = "Row version is missing or empty.", Distinctions = "A stale but present version is a 409 conflict.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "OutputContract.RowVersion.Required";
    [ValidationCodeMetadata(Description = "Handover date is required.", Conditions = "Handover date is missing.", Distinctions = "Completion records exactly one final handover.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string HandoverDateRequired = "OutputContract.HandoverDate.Required";
    [ValidationCodeMetadata(Description = "Handover date must not be in the future.", Conditions = "Handover date is after the current Vietnam business date.", Distinctions = "Today is allowed; a date before signing has its own code.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string HandoverDateInFuture = "OutputContract.HandoverDate.InFuture";
    [ValidationCodeMetadata(Description = "Handover date must not be before the contract was signed.", Conditions = "Handover date is earlier than the signing date.", Distinctions = "The signing day itself is allowed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string HandoverDateBeforeSigning = "OutputContract.HandoverDate.BeforeSigning";
    [ValidationCodeMetadata(Description = "At least one final delivery receipt upload is required.", Conditions = "The final upload list is missing or empty.", Distinctions = "Pinned by amendment v0.3; the domain still requires a final reference.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FinalUploadIdsRequired = "OutputContract.FinalUploadIds.Required";
    [ValidationCodeMetadata(Description = "Final upload identifiers are invalid.", Conditions = "An identifier is empty or duplicated.", Distinctions = "Ownership and purpose are checked when claiming.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string FinalUploadIdsInvalidValue = "OutputContract.FinalUploadIds.InvalidValue";
    [ValidationCodeMetadata(Description = "The primary final upload must be one of the final uploads.", Conditions = "Primary upload is missing or not in the final upload list.", Distinctions = "Selects the primary handover document.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PrimaryFinalUploadIdNotInFinalUploads = "OutputContract.PrimaryFinalUploadId.NotInFinalUploads";
    [ValidationCodeMetadata(Description = "A closure reason is required.", Conditions = "Reason is missing, empty or whitespace when closing short, cancelling or amending.", Distinctions = "Stored trimmed with the ended contract.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonRequired = "OutputContract.Reason.Required";
    [ValidationCodeMetadata(Description = "The closure reason must not exceed 500 characters.", Conditions = "Reason exceeds 500 characters.", Distinctions = "SQL storage boundary; 500 characters are allowed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ReasonTooLong = "OutputContract.Reason.TooLong";
    [ValidationCodeMetadata(Description = "Penalty terms must not exceed 2000 characters.", Conditions = "Penalty terms exceed 2000 characters.", Distinctions = "Optional text; no penalty is calculated.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string PenaltyTermsTooLong = "OutputContract.PenaltyTerms.TooLong";
    [ValidationCodeMetadata(Description = "The delivery schedule input is invalid.", Conditions = "The tranche list is missing, has more than 50 rows, or a row has no deadline or a quantity that is not positive with at most three decimals.", Distinctions = "Totals and deadline order use the ContractItem schedule errors.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ScheduleInvalidValue = "OutputContract.DeliverySchedule.InvalidValue";
    [ValidationCodeMetadata(Description = "The search term must not exceed 200 characters.", Conditions = "The trimmed search term is longer than a buyer name can be.", Distinctions = "List filter; no contract is read.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SearchTermTooLong = "OutputContract.SearchTerm.TooLong";
    [ValidationCodeMetadata(Description = "The status filter is not a contract status.", Conditions = "A number outside the enumeration is sent.", Distinctions = "An unknown name is rejected by model binding.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string StatusInvalidValue = "OutputContract.Status.InvalidValue";
    [ValidationCodeMetadata(Description = "The signing period ends before it starts.", Conditions = "signedTo is earlier than signedFrom.", Distinctions = "Either bound may be left out.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SignedToBeforeSignedFrom = "OutputContract.SignedTo.BeforeSignedFrom";
}

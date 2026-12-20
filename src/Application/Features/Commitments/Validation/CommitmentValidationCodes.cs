using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Commitments.Validation;

public static class CommitmentValidationCodes
{
    [ValidationCodeMetadata(Description = "Row version is required.", Conditions = "Token is omitted or empty.", Distinctions = "Required for revise and withdraw.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string RowVersionRequired = "OutputCommitment.RowVersion.Required";
    [ValidationCodeMetadata(Description = "Commitment update value is invalid.", Conditions = "Invalid quantity, token length, notes or reason length.", Distinctions = "No silent rounding; token eight bytes, notes/reason500.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string UpdateInvalidValue = "OutputCommitment.Update.InvalidValue";
    [ValidationCodeMetadata(Description = "Commitment items are required.", Conditions = "Items are null or empty.", Distinctions = "Atomic single-contract batch.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ItemsRequired = "OutputCommitment.Items.Required";
    [ValidationCodeMetadata(Description = "Commitment item is invalid.", Conditions = "Duplicate item IDs or missing target/invalid quantity or notes.", Distinctions = "Quantity positive scale4/range18,4; notes500.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string ItemsInvalidValue = "OutputCommitment.Items.InvalidValue";
    [ValidationCodeMetadata(Description = "Commitment identifier is required.", Conditions = "Commitment ID is empty.", Distinctions = "Target identity, not actor.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string IdRequired = "OutputCommitment.Id.Required";
    [ValidationCodeMetadata(Description = "Supply request item identifier cannot be empty.", Conditions = "Optional supply item filter is empty.", Distinctions = "Omitted filter selects all active commitments.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ValidationErrorItem)]
    public const string SupplyRequestItemIdRequired = "OutputCommitment.SupplyRequestItemId.Required";
}

using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class SupplyRequestItemErrors
{
    public const string NotFoundCode = "SupplyRequestItem.NotFound";
    public const string ResponseDeadlineExceedsDeliveryCode = "SupplyRequestItem.ResponseDeadlineExceedsDelivery";
    public const string QualityCriteriaRequiredCode = "SupplyRequestItem.QualityCriteriaRequired";

    [ErrorMetadata(NotFoundCode,
        Description = "The supply request item was not found.",
        Conditions = "The specified supply request item identifier does not exist.",
        Distinctions = "Distinct from supply request header errors.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Supply request item with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Response deadline cannot exceed the delivery deadline.",
        Conditions = "ResponseDeadline is strictly later than DeliveryDeadline.",
        Distinctions = "Enforces chronological order on supply request deadlines per SPEC FE-02:155.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ResponseDeadlineExceedsDelivery =
        Error.Validation(ResponseDeadlineExceedsDeliveryCode, "Response deadline cannot be later than the delivery deadline.");

    public const string DeliveryDeadlineExceedsContractCode = "SupplyRequestItem.DeliveryDeadlineExceedsContract";
    [ErrorMetadata(DeliveryDeadlineExceedsContractCode, Description = "The orchards may not deliver later than the cooperative owes the buyer.",
        Conditions = "Creating, editing or publishing a draft whose item has a delivery deadline after the one of its contract item, or moving it there after publishing.",
        Distinctions = "GBR-122; equal dates are allowed.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DeliveryDeadlineExceedsContract =
        Error.Validation(DeliveryDeadlineExceedsContractCode, "The delivery deadline of an item cannot be later than the one of its contract item.");

    [ErrorMetadata(
        Description = "Quality criteria is mandatory and cannot be empty.",
        Conditions = "Supply request item quality criteria is null, empty, or whitespace.",
        Distinctions = "Enforces non-empty quality specifications per SPEC FE-02:156.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QualityCriteriaRequired =
        Error.Validation(QualityCriteriaRequiredCode, "Quality criteria is mandatory for supply request items.");

    public const string ResponseDeadlineNotExtendedCode = "SupplyRequestItem.ResponseDeadlineNotExtended";
    public const string ResponseDeadlineInPastCode = "SupplyRequestItem.ResponseDeadlineInPast";
    public const string HasActiveCommitmentsCode = "SupplyRequestItem.HasActiveCommitments";
    public const string MemberPurchasePriceInvalidCode = "SupplyRequestItem.MemberPurchasePriceInvalid";
    public const string MemberPurchasePriceRequiredCode = "SupplyRequestItem.MemberPurchasePriceRequired";

    [ErrorMetadata(
        Description = "A published response deadline can only be extended.",
        Conditions = "The new response deadline of a published item is earlier than the current one.",
        Distinctions = "GBR-123; equal dates are not a change.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ResponseDeadlineNotExtended =
        Error.Validation(ResponseDeadlineNotExtendedCode, "The new response deadline must be later than the current one.");

    [ErrorMetadata(
        Description = "The new response deadline is in the past.",
        Conditions = "The extended response deadline is earlier than today in Vietnam.",
        Distinctions = "GBR-123; today is allowed.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ResponseDeadlineInPast =
        Error.Validation(ResponseDeadlineInPastCode, "The new response deadline must not be in the past.");

    public const string DeliveryDeadlineInPastCode = "SupplyRequestItem.DeliveryDeadlineInPast";
    [ErrorMetadata(
        Description = "The new delivery deadline is in the past.",
        Conditions = "The delivery deadline of a published item is moved to a day before today in Vietnam.",
        Distinctions = "GBR-123; today is allowed, earlier or later than the current deadline.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DeliveryDeadlineInPast =
        Error.Validation(DeliveryDeadlineInPastCode, "The new delivery deadline must not be in the past.");

    [ErrorMetadata(
        Description = "The item has active commitments.",
        Conditions = "Lowering the quantity or changing quality criteria or member purchase price of an item with a commitment that is not withdrawn (MSG-14).",
        Distinctions = "Raising the quantity and extending the response deadline stay allowed.",
        DefaultHttpStatus = 409,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error HasActiveCommitments =
        Error.Conflict(HasActiveCommitmentsCode, "The item has active commitments; only raising the quantity or extending the deadline is allowed.");

    [ErrorMetadata(
        Description = "The member purchase price is invalid.",
        Conditions = "Price is zero or negative, has more than two decimals or exceeds decimal(18,2).",
        Distinctions = "GBR-124; an orchard never commits at a price of zero.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error MemberPurchasePriceInvalid =
        Error.Validation(MemberPurchasePriceInvalidCode, "The member purchase price must be greater than zero with at most two decimals.");

    [ErrorMetadata(
        Description = "Every item needs a member purchase price before publishing.",
        Conditions = "Publishing a draft that still has an item without a member purchase price (drafts created before AMENDMENT-v0.5).",
        Distinctions = "GBR-124; edit the draft to set the price.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error MemberPurchasePriceRequired =
        Error.Validation(MemberPurchasePriceRequiredCode, "Every item needs a member purchase price before publishing.");

    // AMENDMENT-v0.7 §A4: substandard purchase price ("giá mua hàng dưới chuẩn").
    public const string DowngradedPriceInvalidCode = "SupplyRequestItem.DowngradedPriceInvalid";
    [ErrorMetadata(
        Description = "The substandard purchase price must be positive, have at most two decimals and be below the member purchase price.",
        Conditions = "DowngradedMemberPrice <= 0, has more than two decimals, or is not lower than the item's member purchase price.",
        Distinctions = "Optional; lowering it does not require orchards to reconfirm (AMENDMENT-v0.7 F3).",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DowngradedPriceInvalid =
        Error.Validation(DowngradedPriceInvalidCode, "The substandard purchase price must be positive and lower than the member purchase price.");

    public const string ServiceFeeInvalidCode = "SupplyRequestItem.ServiceFeeInvalid";
    [ErrorMetadata(ServiceFeeInvalidCode, Description = "The service fee per unit is invalid.",
        Conditions = "The fee is negative, has more than two decimals or is above the member purchase price.",
        Distinctions = "Zero means no service fee.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ServiceFeeInvalid = Error.Validation(ServiceFeeInvalidCode, "The service fee must be between zero and the member purchase price, with at most two decimals.");
}

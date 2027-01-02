using HQSCare.Domain.Common;

namespace HQSCare.Domain.Errors;

public static class DeliveryLotErrors
{
    public const string PhiViolationCode = "DeliveryLot.PhiViolation";
    [ErrorMetadata(Description = "The lot was harvested before satisfying its preharvest interval.",
        Conditions = "At least one applicable actual application requires a later harvest date.",
        Distinctions = "Blocks delivery and acceptance of any positive quantity, including after the earliest safe harvest date.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PhiViolation =
        Error.Conflict(PhiViolationCode, "The lot was harvested before satisfying its preharvest interval.");

    public const string PhiEvidenceInsufficientCode = "DeliveryLot.PhiEvidenceInsufficient";
    [ErrorMetadata(Description = "The lot lacks sufficient preharvest interval evidence.",
        Conditions = "The actual harvest date, applicable applications, verified coverage, or historical label basis cannot be established.",
        Distinctions = "Blocks delivery and positive acceptance. An otherwise valid full rejection can still be recorded.",
        DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error PhiEvidenceInsufficient =
        Error.Conflict(PhiEvidenceInsufficientCode, "The lot lacks sufficient preharvest interval evidence.");

    public const string CropSeasonVarietyMismatchCode = "DeliveryLot.CropSeasonVarietyMismatch";
    [ErrorMetadata(Description = "The crop season fruit or variety does not match the contract item.", Conditions = "Trusted crop season variety fruit or specified variety differs from the contract item.",
        Distinctions = "Only evaluated after source ownership and contract scope checks.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CropSeasonVarietyMismatch = Error.Validation(CropSeasonVarietyMismatchCode, "The crop season fruit or variety does not match the contract item.");
    public const string DeliveredQuantityExceedsSupplementaryQuotaCode = "DeliveryLot.DeliveredQuantityExceedsSupplementaryQuota";
    [ErrorMetadata(Description = "The supplementary delivery quota or deadline has been exceeded.", Conditions = "Cumulative delivered plus the new quantity exceeds the supplementary request quantity, or its deadline has passed.",
        Distinctions = "Rejected quantities do not reopen a supplementary quota; ordinary allocations are not a delivery cap.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DeliveredQuantityExceedsSupplementaryQuota = Error.Validation(DeliveredQuantityExceedsSupplementaryQuotaCode, "The supplementary delivery quota or deadline has been exceeded.");
    public const string DeliveryInformationRequiredCode = "DeliveryLot.DeliveryInformationRequired";
    public const string DeliveryInformationTooLongCode = "DeliveryLot.DeliveryInformationTooLong";

    [ErrorMetadata(
        Description = "Delivery information is required.",
        Conditions = "Delivery information is null, empty, or whitespace.",
        Distinctions = "Explicit delivery information is required for new delivery lots; legacy migration provenance is not an insert default.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DeliveryInformationRequired =
        Error.Validation(DeliveryInformationRequiredCode, "Delivery information is required.");

    [ErrorMetadata(
        Description = "Delivery information must not exceed 1000 characters.",
        Conditions = "Delivery information exceeds the nvarchar(1000) storage limit.",
        Distinctions = "Rejects oversized input without truncation before persistence.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DeliveryInformationTooLong =
        Error.Validation(DeliveryInformationTooLongCode, "Delivery information must not exceed 1000 characters.");

    public const string NotFoundCode = "DeliveryLot.NotFound";
    public const string OrchardNotEligibleForDeliveryCode = "DeliveryLot.OrchardNotEligibleForDelivery";
    public const string ContextResolutionFailedCode = "DeliveryLot.ContextResolutionFailed";
    public const string OriginOrchardMismatchCode = "DeliveryLot.OriginOrchardMismatch";
    public const string HarvestRecordMismatchCode = "DeliveryLot.HarvestRecordMismatch";
    public const string SupplementaryRequestMismatchCode = "DeliveryLot.SupplementaryRequestMismatch";
    public const string MassConservationViolationCode = "DeliveryLot.MassConservationViolation";
    public const string RejectionReasonRequiredCode = "DeliveryLot.RejectionReasonRequired";
    public const string DeliveredQuantityMustBePositiveCode = "DeliveryLot.DeliveredQuantityMustBePositive";
    public const string InvalidStatusForInspectionCode = "DeliveryLot.InvalidStatusForInspection";
    public const string QualityResultRequiredCode = "DeliveryLot.QualityResultRequired";

    [ErrorMetadata(NotFoundCode,
        Description = "The delivery lot was not found.",
        Conditions = "The specified delivery lot identifier does not exist or does not belong to the orchard.",
        Distinctions = "Enforces fail-closed resource privacy boundary returning 404.",
        DefaultHttpStatus = 404,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static Error NotFound(Guid id) =>
        Error.NotFound(NotFoundCode, $"Delivery lot with identifier '{id}' was not found.");

    [ErrorMetadata(
        Description = "Orchard is not eligible for delivery for this contract item.",
        Conditions = "Member orchard has neither an active contract allocation nor an open supplementary request for the requested item.",
        Distinctions = "Enforces fail-closed delivery eligibility precondition per SPEC FE-02:159.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OrchardNotEligibleForDelivery =
        Error.Validation(OrchardNotEligibleForDeliveryCode, "Orchard does not hold a valid contract allocation or open supplementary request for this item.");

    [ErrorMetadata(
        Description = "Required contextual entities could not be resolved or contain mismatched identifiers.",
        Conditions = "One or more required context entities are null or identifier arguments do not match context entity IDs.",
        Distinctions = "Enforces fail-closed context resolution validation per SPEC FE-02:160.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ContextResolutionFailed =
        Error.Validation(ContextResolutionFailedCode, "Required entity context is missing or mismatched for delivery lot validation.");

    [ErrorMetadata(
        Description = "Crop season or zone does not belong to the delivering member orchard.",
        Conditions = "CropSeason.ZoneId != DeliveryLot.ZoneId or CropSeason.Zone.MemberOrchardId != DeliveryLot.MemberOrchardId.",
        Distinctions = "Enforces geographical and seasonal origin integrity per SPEC FE-02:161.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error OriginOrchardMismatch =
        Error.Validation(OriginOrchardMismatchCode, "Crop season and zone must belong to the delivering member orchard.");

    [ErrorMetadata(
        Description = "Harvest record does not match the season, zone, or delivering orchard.",
        Conditions = "HarvestRecordId is supplied but does not match CropSeasonId, ZoneId, or orchard ownership.",
        Distinctions = "Enforces harvest traceability consistency per SPEC FE-02:162.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error HarvestRecordMismatch =
        Error.Validation(HarvestRecordMismatchCode, "Attached harvest record does not align with the delivery lot season, zone, or orchard.");

    [ErrorMetadata(
        Description = "Supplementary request does not match orchard, contract item, or is not in Open status.",
        Conditions = "SupplementaryRequestId is supplied but does not match MemberOrchardId, ContractItemId, or is not Open.",
        Distinctions = "Enforces supplementary delivery alignment per SPEC FE-02:163.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error SupplementaryRequestMismatch =
        Error.Validation(SupplementaryRequestMismatchCode, "Supplementary request does not match the orchard, item, or is not currently open.");

    [ErrorMetadata(
        Description = "QC mass conservation violation or scale limit exceeded.",
        Conditions = "AcceptedQuantity + RejectedQuantity != ReceivedQuantity (the weighed quantity, AMENDMENT-v0.7) or scale exceeds 3 decimal places.",
        Distinctions = "Enforces physical mass conservation invariant and scale guard per SPEC FE-02:165.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error MassConservationViolation =
        Error.Validation(MassConservationViolationCode, "Sum of accepted and rejected quantities must equal the received quantity, and scale cannot exceed 3 decimal places.");

    [ErrorMetadata(
        Description = "Rejection reason is required when rejected quantity is positive.",
        Conditions = "RejectedQuantity > 0 and RejectionReason is empty or null.",
        Distinctions = "Enforces QC rejection documentation per SPEC FE-02:166.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RejectionReasonRequired =
        Error.Validation(RejectionReasonRequiredCode, "A rejection reason must be provided when rejected quantity is greater than zero.");

    [ErrorMetadata(
        Description = "Delivered quantity must be greater than zero.",
        Conditions = "Delivered quantity is less than or equal to zero.",
        Distinctions = "Enforces strictly positive delivery volume.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DeliveredQuantityMustBePositive =
        Error.Validation(DeliveredQuantityMustBePositiveCode, "Delivered quantity must be greater than zero.");

    [ErrorMetadata(
        Description = "Delivery lot is not in Received status for quality inspection.",
        Conditions = "DeliveryLot.Status != DeliveryLotStatus.Received (weigh the lot first, AMENDMENT-v0.7).",
        Distinctions = "Enforces inspection lifecycle guard per SPEC FE-02:154,170, prohibiting repeated inspection.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error InvalidStatusForInspection =
        Error.Validation(InvalidStatusForInspectionCode, "Delivery lot must be in Delivered status to perform quality inspection.");

    [ErrorMetadata(
        Description = "Quality result conclusion is required for inspection.",
        Conditions = "QualityResult is null, empty, or whitespace when performing inspection.",
        Distinctions = "Enforces mandatory QC conclusion per SPEC FE-02:155,171.",
        DefaultHttpStatus = 400,
        Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error QualityResultRequired =
        Error.Validation(QualityResultRequiredCode, "Quality result conclusion is required and cannot be empty.");

    // FE-02 AMENDMENT-v0.5 §3 (GBR-125, GBR-128, GBR-129).
    public const string NotEditableCode = "DeliveryLot.NotEditable";
    [ErrorMetadata(Description = "The delivery lot can no longer be edited or cancelled.", Conditions = "The lot is not in Delivered status (already inspected or cancelled).",
        Distinctions = "Only lots awaiting inspection can be edited or cancelled by their owner; inspection corrections use their own endpoint.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotEditable = Error.Conflict(NotEditableCode, "Only delivery lots awaiting inspection can be edited or cancelled.");

    public const string NoChangesCode = "DeliveryLot.NoChanges";
    [ErrorMetadata(Description = "The request does not change the delivery lot.", Conditions = "Every submitted value equals the current value of the lot.",
        Distinctions = "Prevents empty history entries and notifications.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NoChanges = Error.Validation(NoChangesCode, "The request does not change the delivery lot.");

    public const string DeliveryTripReferenceTooLongCode = "DeliveryLot.DeliveryTripReferenceTooLong";
    [ErrorMetadata(Description = "The delivery trip reference must not exceed 50 characters.", Conditions = "The trimmed trip reference is longer than 50 characters.",
        Distinctions = "Not returned over HTTP because the validator rejects the input first.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DeliveryTripReferenceTooLong = Error.Validation(DeliveryTripReferenceTooLongCode, "The delivery trip reference must not exceed 50 characters.");

    public const string AllocationExceededConfirmationRequiredCode = "DeliveryLot.AllocationExceededConfirmationRequired";
    [ErrorMetadata(Description = "The delivery exceeds the orchard allocation and must be confirmed.", Conditions = "The orchard delivered total for the item (pending by delivered, inspected by accepted, cancelled excluded, supplementary lots excluded) plus this lot exceeds its allocation and confirmAboveAllocation is not true.",
        Distinctions = "Warning gate (MSG-88): resubmit with confirmAboveAllocation=true; accepted quantity above allocation still counts toward progress.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AllocationExceededConfirmationRequired = Error.Validation(AllocationExceededConfirmationRequiredCode, "The delivery exceeds the orchard allocation; confirm to continue.");

    // FE-02 AMENDMENT-v0.5 §4 (GBR-126).
    public const string NotInspectedCode = "DeliveryLot.NotInspected";
    [ErrorMetadata(Description = "Only an inspected delivery lot can have its inspection result corrected.", Conditions = "The lot is still awaiting inspection or has been cancelled.",
        Distinctions = "First inspection uses the inspect endpoint; corrections require an existing result.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotInspected = Error.Conflict(NotInspectedCode, "Only an inspected delivery lot can have its inspection result corrected.");

    // FE-02 AMENDMENT-v0.6 §4 (GBR-132, GBR-133).
    public const string TermsReconfirmationRequiredCode = "DeliveryLot.TermsReconfirmationRequired";
    [ErrorMetadata(Description = "The orchard must reconfirm its commitment before delivering.", Conditions = "Creating a lot, or raising a lot's quantity, while the orchard's commitment for the item awaits reconfirmation of changed terms (MSG-98).",
        Distinctions = "Lowering the quantity, changing the date or delivery information and cancelling stay allowed; orchards without a commitment are not checked.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error TermsReconfirmationRequired = Error.Conflict(TermsReconfirmationRequiredCode, "Reconfirm the commitment under the changed terms before delivering.");

    public const string HarvestUnitMismatchCode = "DeliveryLot.HarvestUnitMismatch";
    [ErrorMetadata(Description = "The item is not measured by mass, so the lot cannot be compared with the harvest.", Conditions = "Creating a lot for an item whose unit code is not KG, TA or TAN (MSG-101).",
        Distinctions = "Harvest records are always kept in kilograms; existing lots of such items are left unchecked when edited.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error HarvestUnitMismatch = Error.Validation(HarvestUnitMismatchCode, "The item is not measured in kg, quintal or tonne, so it cannot be checked against the harvest record.");

    public const string ExceedsHarvestRemainingCode = "DeliveryLot.ExceedsHarvestRemaining";
    [ErrorMetadata(Description = "The lot exceeds what is left of its harvest record.", Conditions = "Kilograms of the non-cancelled lots of the harvest record in any contract, plus this lot, exceed the harvested total (MSG-100).",
        Distinctions = "Weighed and inspected lots count their received quantity, others their declared quantity; an edited lot is not counted against itself; cancelling a lot frees its share.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ExceedsHarvestRemaining = Error.Validation(ExceedsHarvestRemainingCode, "The lot exceeds the quantity left on the harvest record.");

    // FE-02 AMENDMENT-v0.7 §A2–A3 (GBR-136, GBR-137, GBR-139).
    public const string NotDeliveredCode = "DeliveryLot.NotDelivered";
    [ErrorMetadata(Description = "Only a lot awaiting receipt can be weighed.", Conditions = "Recording a receipt for a lot that is not in Delivered status.",
        Distinctions = "Corrections of an existing weighing use the receipt-corrections endpoint.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotDelivered = Error.Conflict(NotDeliveredCode, "Only a delivery lot awaiting receipt can be received.");

    public const string NotReceivedCode = "DeliveryLot.NotReceived";
    [ErrorMetadata(Description = "The lot is not weighed and awaiting inspection.", Conditions = "Correcting or responding to a weighing of a lot that is not in Received status.",
        Distinctions = "After inspection the weighing is final; inspection itself returns DeliveryLot.InvalidStatusForInspection.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error NotReceived = Error.Conflict(NotReceivedCode, "Only a received delivery lot awaiting inspection allows this action.");

    public const string ReceivedQuantityInvalidCode = "DeliveryLot.ReceivedQuantityInvalid";
    [ErrorMetadata(Description = "The weighed quantity must be greater than zero with at most 3 decimal places.", Conditions = "ReceivedQuantity <= 0 or has more than 3 decimal places.",
        Distinctions = "The weighed quantity may exceed the declared quantity.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReceivedQuantityInvalid = Error.Validation(ReceivedQuantityInvalidCode, "The received quantity must be greater than zero with at most 3 decimal places.");

    public const string WeighingNoteRequiredCode = "DeliveryLot.WeighingNoteRequired";
    [ErrorMetadata(Description = "A weighing note is required for a difference above 5%.", Conditions = "|declared - weighed| / declared > 5% and the weighing note is empty (MSG-105).",
        Distinctions = "Exactly 5% needs no note; applies to receipts and their corrections.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error WeighingNoteRequired = Error.Validation(WeighingNoteRequiredCode, "Enter a weighing note for a difference above 5%.");

    public const string ReceiptDisputeReasonRequiredCode = "DeliveryLot.ReceiptDisputeReasonRequired";
    [ErrorMetadata(Description = "Disputing a weighing requires a reason.", Conditions = "The owner disputes a receipt without a reason.",
        Distinctions = "Acknowledging needs no reason.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReceiptDisputeReasonRequired = Error.Validation(ReceiptDisputeReasonRequiredCode, "Enter the reason for disputing the weighing.");

    public const string ReceiptTextTooLongCode = "DeliveryLot.ReceiptTextTooLong";
    [ErrorMetadata(Description = "A weighing note, dispute reason or destruction reason exceeds 500 characters.", Conditions = "The trimmed text is longer than 500 characters.",
        Distinctions = "Not returned over HTTP because the validators reject the input first.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error ReceiptTextTooLong = Error.Validation(ReceiptTextTooLongCode, "The text must not exceed 500 characters.");

    public const string RejectionDispositionRequiredCode = "DeliveryLot.RejectionDispositionRequired";
    [ErrorMetadata(Description = "The rejected quantity must be split into substandard purchase, return and destruction.", Conditions = "Rejected quantity > 0 and downgraded + returned + destroyed differs from it, a part is negative or has more than 3 decimal places (MSG-107).",
        Distinctions = "Lots inspected before AMENDMENT-v0.7 may keep an empty disposition while their rejected quantity is unchanged.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error RejectionDispositionRequired = Error.Validation(RejectionDispositionRequiredCode, "Choose how the rejected quantity is handled.");

    public const string DestructionReasonRequiredCode = "DeliveryLot.DestructionReasonRequired";
    [ErrorMetadata(Description = "Destroying rejected fruit requires a reason.", Conditions = "Destroyed quantity > 0 and the destruction reason is empty.",
        Distinctions = "Returned and substandard quantities need no reason.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DestructionReasonRequired = Error.Validation(DestructionReasonRequiredCode, "Enter the reason for destroying the rejected quantity.");

    public const string DowngradedPriceMissingCode = "DeliveryLot.DowngradedPriceMissing";
    [ErrorMetadata(Description = "The item has no substandard purchase price.", Conditions = "Downgraded quantity > 0 while the supply request item has no DowngradedMemberPrice (MSG-108).",
        Distinctions = "Return or destroy the quantity instead, or set the price on the supply request first.", DefaultHttpStatus = 400, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error DowngradedPriceMissing = Error.Validation(DowngradedPriceMissingCode, "This item has no substandard purchase price.");

    public const string AcceptedBelowShippedCode = "DeliveryLot.AcceptedBelowShipped";
    [ErrorMetadata(AcceptedBelowShippedCode, Description = "The accepted quantity cannot fall below what was already shipped.",
        Conditions = "Correcting an inspection to an accepted quantity below the quantity shipped to the buyer from this lot.",
        Distinctions = "Record a buyer return when shipped goods come back.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error AcceptedBelowShipped = Error.Conflict(AcceptedBelowShippedCode, "The accepted quantity cannot be lower than the quantity already shipped from this lot.");

    public const string CodeAlreadyExistsCode = "DeliveryLot.CodeAlreadyExists";
    [ErrorMetadata(CodeAlreadyExistsCode, Description = "The lot code is already used.",
        Conditions = "Another delivery lot, of any orchard, has the same lot code (not case-sensitive).",
        Distinctions = "Distinct from Common.UniqueConstraintViolation, so the form can point at the code.", DefaultHttpStatus = 409, Location = ErrorPayloadLocation.ErrorCode)]
    public static readonly Error CodeAlreadyExists = Error.Conflict(CodeAlreadyExistsCode, "The lot code is already used.");
}

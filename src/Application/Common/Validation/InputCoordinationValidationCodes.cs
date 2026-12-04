namespace HQSCare.Application.Common.Validation;

public static class InputCoordinationValidationCodes
{
    [ValidationCodeMetadata(Description = "Registration start date is required.", Conditions = "A new campaign omits RegistrationStartDate.", Distinctions = "Legacy stored campaigns may have an unknown start date.")]
    public const string RegistrationStartDateRequired = "InputCampaign.RegistrationStartDate.Required";

    [ValidationCodeMetadata(Description = "Registration start date must not be after the deadline.", Conditions = "RegistrationStartDate is later than RegistrationDeadline.", Distinctions = "There is no invented constraint on expected delivery date.")]
    public const string RegistrationStartDateOutOfRange = "InputCampaign.RegistrationStartDate.OutOfRange";
    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignInputProductIdRequired = "InputCampaign.InputProductId.Required";

    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignUnitIdRequired = "InputCampaign.UnitId.Required";

    [ValidationCodeMetadata(Description = "EstimatedUnitPrice is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignEstimatedUnitPriceRequired = "InputCampaign.EstimatedUnitPrice.Required";

    [ValidationCodeMetadata(Description = "EstimatedUnitPrice is outside its supported range or precision.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignEstimatedUnitPriceOutOfRange = "InputCampaign.EstimatedUnitPrice.OutOfRange";

    [ValidationCodeMetadata(Description = "Offered quantity must be positive and use at most four decimal places.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignOfferedQuantityOutOfRange = "InputCampaign.OfferedQuantity.OutOfRange";

    [ValidationCodeMetadata(Description = "CampaignName is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignCampaignNameRequired = "InputCampaign.CampaignName.Required";

    [ValidationCodeMetadata(Description = "CampaignName must not exceed 200 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignCampaignNameTooLong = "InputCampaign.CampaignName.TooLong";

    [ValidationCodeMetadata(Description = "Mode is invalid.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignModeInvalidValue = "InputCampaign.Mode.InvalidValue";

    [ValidationCodeMetadata(Description = "SupplierArrangement is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignSupplierArrangementRequired = "InputCampaign.SupplierArrangement.Required";

    [ValidationCodeMetadata(Description = "SupplierArrangement must not exceed 250 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignSupplierArrangementTooLong = "InputCampaign.SupplierArrangement.TooLong";

    [ValidationCodeMetadata(Description = "RegistrationDeadline is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignRegistrationDeadlineRequired = "InputCampaign.RegistrationDeadline.Required";

    [ValidationCodeMetadata(Description = "DeliveryWindowNote must not exceed 500 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignDeliveryWindowNoteTooLong = "InputCampaign.DeliveryWindowNote.TooLong";

    [ValidationCodeMetadata(Description = "Notes must not exceed 1000 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignNotesTooLong = "InputCampaign.Notes.TooLong";

    [ValidationCodeMetadata(Description = "Items is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignItemsRequired = "InputCampaign.Items.Required";

    [ValidationCodeMetadata(Description = "Items must contain between 1 and 100 entries.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignItemsOutOfRange = "InputCampaign.Items.OutOfRange";

    [ValidationCodeMetadata(Description = "Items must not contain null or duplicate entries.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignItemsDuplicate = "InputCampaign.Items.Duplicate";

    [ValidationCodeMetadata(Description = "Items contains an invalid entry.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignItemsInvalidValue = "InputCampaign.Items.InvalidValue";

    [ValidationCodeMetadata(Description = "The original version is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignExpectedVersionRequired = "InputCampaign.ExpectedVersion.Required";

    [ValidationCodeMetadata(Description = "Version must contain exactly eight bytes.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignExpectedVersionInvalidFormat = "InputCampaign.ExpectedVersion.InvalidFormat";

    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputDemandTargetOrchardIdRequired = "InputDemand.TargetOrchardId.Required";

    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputDemandCampaignItemIdRequired = "InputDemand.CampaignItemId.Required";

    [ValidationCodeMetadata(Description = "RequestedQuantity is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputDemandRequestedQuantityRequired = "InputDemand.RequestedQuantity.Required";

    [ValidationCodeMetadata(Description = "RequestedQuantity is outside its supported range or precision.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputDemandRequestedQuantityOutOfRange = "InputDemand.RequestedQuantity.OutOfRange";

    [ValidationCodeMetadata(Description = "Reason is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputDemandReasonRequired = "InputDemand.Reason.Required";

    [ValidationCodeMetadata(Description = "Reason must not exceed 500 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputDemandReasonTooLong = "InputDemand.Reason.TooLong";

    [ValidationCodeMetadata(Description = "The original version is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputDemandExpectedVersionRequired = "InputDemand.ExpectedVersion.Required";

    [ValidationCodeMetadata(Description = "Version must contain exactly eight bytes.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputDemandExpectedVersionInvalidFormat = "InputDemand.ExpectedVersion.InvalidFormat";

    [ValidationCodeMetadata(Description = "An optional target identifier must not be empty.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignCampaignItemIdRequired = "InputCampaign.CampaignItemId.Required";

    [ValidationCodeMetadata(Description = "PurchasedQuantity is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignPurchasedQuantityRequired = "InputCampaign.PurchasedQuantity.Required";

    [ValidationCodeMetadata(Description = "PurchasedQuantity is outside its supported range or precision.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignPurchasedQuantityOutOfRange = "InputCampaign.PurchasedQuantity.OutOfRange";

    [ValidationCodeMetadata(Description = "UnitPrice is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignUnitPriceRequired = "InputCampaign.UnitPrice.Required";

    [ValidationCodeMetadata(Description = "UnitPrice is outside its supported range or precision.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignUnitPriceOutOfRange = "InputCampaign.UnitPrice.OutOfRange";

    [ValidationCodeMetadata(Description = "SupplierReference is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignSupplierReferenceRequired = "InputCampaign.SupplierReference.Required";

    [ValidationCodeMetadata(Description = "SupplierReference must not exceed 100 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignSupplierReferenceTooLong = "InputCampaign.SupplierReference.TooLong";

    [ValidationCodeMetadata(Description = "ExpectedDeliveryDate is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignExpectedDeliveryDateRequired = "InputCampaign.ExpectedDeliveryDate.Required";

    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputDemandDemandIdRequired = "InputDemand.DemandId.Required";

    [ValidationCodeMetadata(Description = "AllocatedQuantity is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputDemandAllocatedQuantityRequired = "InputDemand.AllocatedQuantity.Required";

    [ValidationCodeMetadata(Description = "AllocatedQuantity is outside its supported range or precision.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputDemandAllocatedQuantityOutOfRange = "InputDemand.AllocatedQuantity.OutOfRange";

    [ValidationCodeMetadata(Description = "Reason is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignReasonRequired = "InputCampaign.Reason.Required";

    [ValidationCodeMetadata(Description = "Reason must not exceed 500 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignReasonTooLong = "InputCampaign.Reason.TooLong";

    [ValidationCodeMetadata(Description = "Allocations is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignAllocationsRequired = "InputCampaign.Allocations.Required";

    [ValidationCodeMetadata(Description = "Allocations must contain between 1 and 100 entries.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignAllocationsOutOfRange = "InputCampaign.Allocations.OutOfRange";

    [ValidationCodeMetadata(Description = "Allocations must not contain null or duplicate entries.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignAllocationsDuplicate = "InputCampaign.Allocations.Duplicate";

    [ValidationCodeMetadata(Description = "Allocations contains an invalid entry.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignAllocationsInvalidValue = "InputCampaign.Allocations.InvalidValue";

    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string SupplierDeliveryCampaignItemIdRequired = "SupplierDelivery.CampaignItemId.Required";

    [ValidationCodeMetadata(Description = "ReceivedQuantity is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string SupplierDeliveryReceivedQuantityRequired = "SupplierDelivery.ReceivedQuantity.Required";

    [ValidationCodeMetadata(Description = "ReceivedQuantity is outside its supported range or precision.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string SupplierDeliveryReceivedQuantityOutOfRange = "SupplierDelivery.ReceivedQuantity.OutOfRange";

    [ValidationCodeMetadata(Description = "Note must not exceed 1000 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string SupplierDeliveryNoteTooLong = "SupplierDelivery.Note.TooLong";

    [ValidationCodeMetadata(Description = "DeliveryReference is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string SupplierDeliveryDeliveryReferenceRequired = "SupplierDelivery.DeliveryReference.Required";

    [ValidationCodeMetadata(Description = "DeliveryReference must not exceed 100 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string SupplierDeliveryDeliveryReferenceTooLong = "SupplierDelivery.DeliveryReference.TooLong";

    [ValidationCodeMetadata(Description = "DeliveryDate is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignDeliveryDateRequired = "InputCampaign.DeliveryDate.Required";

    [ValidationCodeMetadata(Description = "Lines is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string SupplierDeliveryLinesRequired = "SupplierDelivery.Lines.Required";

    [ValidationCodeMetadata(Description = "Lines must contain between 1 and 100 entries.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string SupplierDeliveryLinesOutOfRange = "SupplierDelivery.Lines.OutOfRange";

    [ValidationCodeMetadata(Description = "Lines must not contain null or duplicate entries.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string SupplierDeliveryLinesDuplicate = "SupplierDelivery.Lines.Duplicate";

    [ValidationCodeMetadata(Description = "Lines contains an invalid entry.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string SupplierDeliveryLinesInvalidValue = "SupplierDelivery.Lines.InvalidValue";

    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverCampaignItemIdRequired = "InputHandover.CampaignItemId.Required";

    [ValidationCodeMetadata(Description = "HandoverQuantity is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverHandoverQuantityRequired = "InputHandover.HandoverQuantity.Required";

    [ValidationCodeMetadata(Description = "HandoverQuantity is outside its supported range or precision.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverHandoverQuantityOutOfRange = "InputHandover.HandoverQuantity.OutOfRange";

    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverTargetOrchardIdRequired = "InputHandover.TargetOrchardId.Required";

    [ValidationCodeMetadata(Description = "HandoverCode is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverHandoverCodeRequired = "InputHandover.HandoverCode.Required";

    [ValidationCodeMetadata(Description = "HandoverCode must not exceed 50 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverHandoverCodeTooLong = "InputHandover.HandoverCode.TooLong";

    [ValidationCodeMetadata(Description = "HandoverDate is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignHandoverDateRequired = "InputCampaign.HandoverDate.Required";

    [ValidationCodeMetadata(Description = "Notes must not exceed 500 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverNotesTooLong = "InputHandover.Notes.TooLong";

    [ValidationCodeMetadata(Description = "Lines is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverLinesRequired = "InputHandover.Lines.Required";

    [ValidationCodeMetadata(Description = "Lines must contain between 1 and 100 entries.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverLinesOutOfRange = "InputHandover.Lines.OutOfRange";

    [ValidationCodeMetadata(Description = "Lines must not contain null or duplicate entries.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverLinesDuplicate = "InputHandover.Lines.Duplicate";

    [ValidationCodeMetadata(Description = "Lines contains an invalid entry.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverLinesInvalidValue = "InputHandover.Lines.InvalidValue";

    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverHandoverLineIdRequired = "InputHandover.HandoverLineId.Required";

    [ValidationCodeMetadata(Description = "ReceivedQuantity is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverReceivedQuantityRequired = "InputHandover.ReceivedQuantity.Required";

    [ValidationCodeMetadata(Description = "ReceivedQuantity is outside its supported range or precision.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverReceivedQuantityOutOfRange = "InputHandover.ReceivedQuantity.OutOfRange";

    [ValidationCodeMetadata(Description = "DiscrepancyReason must not exceed 500 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverDiscrepancyReasonTooLong = "InputHandover.DiscrepancyReason.TooLong";

    [ValidationCodeMetadata(Description = "An inventory item is required for a positive receipt.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverInventoryItemIdRequired = "InputHandover.InventoryItemId.Required";

    [ValidationCodeMetadata(Description = "The original version is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverExpectedInventoryVersionRequired = "InputHandover.ExpectedInventoryVersion.Required";

    [ValidationCodeMetadata(Description = "Version must contain exactly eight bytes.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverExpectedInventoryVersionInvalidFormat = "InputHandover.ExpectedInventoryVersion.InvalidFormat";

    [ValidationCodeMetadata(Description = "The original version is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverExpectedVersionRequired = "InputHandover.ExpectedVersion.Required";

    [ValidationCodeMetadata(Description = "Version must contain exactly eight bytes.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverExpectedVersionInvalidFormat = "InputHandover.ExpectedVersion.InvalidFormat";

    [ValidationCodeMetadata(Description = "Page offset exceeds the supported range.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignPageNumberOutOfRange = "InputCampaign.PageNumber.OutOfRange";

    [ValidationCodeMetadata(Description = "Page size must be between 1 and 100.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignPageSizeOutOfRange = "InputCampaign.PageSize.OutOfRange";

    [ValidationCodeMetadata(Description = "SearchTerm must not exceed 100 characters.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignSearchTermTooLong = "InputCampaign.SearchTerm.TooLong";

    [ValidationCodeMetadata(Description = "Status is invalid.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignStatusInvalidValue = "InputCampaign.Status.InvalidValue";

    [ValidationCodeMetadata(Description = "HandoverStatus is invalid.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignHandoverStatusInvalidValue = "InputCampaign.HandoverStatus.InvalidValue";

    [ValidationCodeMetadata(Description = "An optional target identifier must not be empty.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignTargetOrchardIdRequired = "InputCampaign.TargetOrchardId.Required";

    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignCampaignIdRequired = "InputCampaign.CampaignId.Required";

    [ValidationCodeMetadata(Description = "Pagination is invalid.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignPageInvalidValue = "InputCampaign.Page.InvalidValue";

    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignIdRequired = "InputCampaign.Id.Required";

    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputHandoverIdRequired = "InputHandover.Id.Required";

    [ValidationCodeMetadata(Description = "Request body is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignBodyRequired = "InputCampaign.Body.Required";

    [ValidationCodeMetadata(Description = "Request body is invalid.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputCampaignBodyInvalidValue = "InputCampaign.Body.InvalidValue";

    [ValidationCodeMetadata(Description = "The target identifier is required.", Conditions = "The FE-01 request field violates its documented validation rule.", Distinctions = "Validation only; ownership, state and concurrent updates are checked separately.")]
    public const string InputDemandIdRequired = "InputDemand.Id.Required";

}

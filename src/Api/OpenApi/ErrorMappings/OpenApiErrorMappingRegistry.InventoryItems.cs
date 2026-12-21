using HQSCare.Api.Controllers;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Application.Features.InventoryItems.Validation;

namespace HQSCare.Api.OpenApi;

public sealed partial class OpenApiErrorMappingRegistry
{
    private void RegisterInventoryItems()
    {
        ForAction<InventoryItemsController>(nameof(InventoryItemsController.CorrectReceiptPriceAsync),
            "InventoryItems_CorrectReceiptPrice", mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(400, ErrorPayloadLocation.ValidationErrorItem, InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.ItemIdRequired, InventoryItemValidationCodes.RowVersionInvalidFormat,
                    InventoryItemValidationCodes.PackagePriceOutOfRange, InventoryItemValidationCodes.ReasonInvalidValue);
                mapping.AddOperationErrors(400, ErrorPayloadLocation.ErrorCode, InventoryItemErrors.ReceiptValueOutOfRange.Code);
                mapping.AddOperationErrors(404, ErrorPayloadLocation.ErrorCode, MemberOrchardErrors.NotFoundCode,
                    InventoryItemErrors.NotFoundCode, InventoryItemErrors.ReceiptNotFound.Code);
                mapping.AddOperationErrors(409, ErrorPayloadLocation.ErrorCode, InventoryItemErrors.ReceiptCorrectionLocked.Code);
            });

        // UC-068 Manage Orchard Inventory Items
        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.GetItemsAsync),
            expectedOperationId: "InventoryItems_GetItems",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    CommonValidationCodes.SearchTermTooLong,
                    InventoryItemValidationCodes.ItemTypeInvalidValue,
                    InventoryItemValidationCodes.StatusInvalidValue,
                    InventoryItemValidationCodes.SortByInvalidValue,
                    CommonValidationCodes.SortDirectionInvalidValue);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.GetItemAsync),
            expectedOperationId: "InventoryItems_GetItem",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.GetMovementsAsync),
            expectedOperationId: "InventoryItems_GetMovements",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-query");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    CommonValidationCodes.PageNumberOutOfRange,
                    CommonValidationCodes.PageSizeOutOfRange,
                    InventoryItemValidationCodes.FromDateOutOfRange,
                    InventoryItemValidationCodes.ToDateOutOfRange,
                    InventoryItemValidationCodes.ToDateBeforeFromDate);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.CreateItemAsync),
            expectedOperationId: "InventoryItems_CreateItem",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    ProductUnitErrors.InvalidConfiguration.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.ItemTypeRequired,
                    InventoryItemValidationCodes.ItemTypeInvalidValue,
                    InventoryItemValidationCodes.ItemNameRequired,
                    InventoryItemValidationCodes.ItemNameTooLong,
                    InventoryItemValidationCodes.StockUnitIdRequired,
                    InventoryItemValidationCodes.InputProductIdInvalidValue,
                    InventoryItemValidationCodes.ConversionFactorOutOfRange,
                    InventoryItemValidationCodes.PurchasePackageUnitIdInvalidValue,
                    InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A reusable tool cannot have a shared product, a purchase package unit or a conversion factor other than 1.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidPackageSize.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The purchase package unit equals the stock unit while the conversion factor is not 1.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The stock unit or the purchase package unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InputProductErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The shared input product does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.StockUnitInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The stock unit is inactive and cannot be selected.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.InputProductInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The shared input product is inactive and cannot be mapped.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ProductAlreadyMapped.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The shared input product is already mapped to another inventory item of this orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.PackageUnitInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The purchase package unit is inactive and cannot be selected.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.DuplicateName.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Another active inventory item of this orchard already has this name.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.UpdateItemAsync),
            expectedOperationId: "InventoryItems_UpdateItem",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    ProductUnitErrors.InvalidConfiguration.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    InventoryItemValidationCodes.RowVersionRequired,
                    InventoryItemValidationCodes.RowVersionInvalidFormat,
                    InventoryItemValidationCodes.ItemNameRequired,
                    InventoryItemValidationCodes.ItemNameTooLong,
                    InventoryItemValidationCodes.StockUnitIdRequired,
                    InventoryItemValidationCodes.InputProductIdInvalidValue,
                    InventoryItemValidationCodes.ConversionFactorOutOfRange,
                    InventoryItemValidationCodes.PurchasePackageUnitIdInvalidValue,
                    InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "A reusable tool cannot have a shared product, a purchase package unit or a conversion factor other than 1.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidPackageSize.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The purchase package unit equals the stock unit while the conversion factor is not 1.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The newly selected stock unit or purchase package unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InputProductErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The newly mapped shared input product does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ItemRetired.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is retired; reactivate it before changing it.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.UnitCannotBeChanged.Code,
                    ErrorPayloadLocation.ErrorCode, "The stock unit cannot change once the item has stock movements.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.StockUnitInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The newly selected stock unit is inactive.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.InputProductInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The newly mapped shared input product is inactive.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ProductAlreadyMapped.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The shared input product is already mapped to another inventory item of this orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ConversionFactorLocked.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The default conversion factor cannot change after the first stock receipt.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.PackageUnitInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The newly selected purchase package unit is inactive.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.DuplicateName.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Another active inventory item of this orchard already has this name.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.UpdateItemStatusAsync),
            expectedOperationId: "InventoryItems_UpdateItemStatus",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    InventoryItemValidationCodes.IsActiveRequired,
                    InventoryItemValidationCodes.RowVersionRequired,
                    InventoryItemValidationCodes.RowVersionInvalidFormat);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.AlreadyActive.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is already active.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.AlreadyRetired.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is already retired.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.DuplicateName.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Reactivating would create a second active item with the same name in this orchard.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.RecordMaterialReceiptAsync),
            expectedOperationId: "InventoryItems_RecordMaterialReceipt",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(StatusCodes.Status409Conflict, ErrorPayloadLocation.ErrorCode,
                    ProductUnitErrors.InvalidConfiguration.Code);
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    InventoryItemValidationCodes.RowVersionRequired,
                    InventoryItemValidationCodes.RowVersionInvalidFormat,
                    InventoryItemValidationCodes.ReceivedAtRequired,
                    InventoryItemValidationCodes.ReceivedAtOutOfRange,
                    InventoryItemValidationCodes.PackageQuantityRequired,
                    InventoryItemValidationCodes.PackageQuantityOutOfRange,
                    InventoryItemValidationCodes.PackagePriceRequired,
                    InventoryItemValidationCodes.PackagePriceOutOfRange,
                    InventoryItemValidationCodes.SourceTypeRequired,
                    InventoryItemValidationCodes.SourceTypeInvalidValue,
                    InventoryItemValidationCodes.NoteTooLong,
                    InventoryItemValidationCodes.PackageUnitIdInvalidValue,
                    InventoryItemValidationCodes.PackageUnitIdRequired,
                    InventoryItemValidationCodes.QuantityPerPackageRequired,
                    InventoryItemValidationCodes.QuantityPerPackageOutOfRange);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only consumable materials can record stock receipts.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidConversionFactor.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The conversion factor of the inventory item must be greater than zero.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidReceiptPrice.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Package quantity and package price must be greater than zero.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.ReceiptValueOutOfRange.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Derived stock receipt quantity, price, or cost exceeds supported range or precision.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidPackageSize.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The package unit equals the stock unit while the quantity per package is not 1.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The selected package unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ItemRetired.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is retired; reactivate it before recording receipts.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.PackageUnitInactive.Code,
                    ErrorPayloadLocation.ErrorCode, "The selected package unit is inactive.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.RecordToolPurchaseAsync),
            expectedOperationId: "InventoryItems_RecordToolPurchase",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    InventoryItemValidationCodes.RowVersionRequired,
                    InventoryItemValidationCodes.RowVersionInvalidFormat,
                    InventoryItemValidationCodes.PurchasedAtRequired,
                    InventoryItemValidationCodes.PurchasedAtOutOfRange,
                    InventoryItemValidationCodes.QuantityRequired,
                    InventoryItemValidationCodes.QuantityOutOfRange,
                    InventoryItemValidationCodes.AmountRequired,
                    InventoryItemValidationCodes.AmountOutOfRange,
                    InventoryItemValidationCodes.NoteTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only reusable tools can record tool purchases.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidToolQuantity.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Tool transaction quantity must be a positive integer.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidToolPrice.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Tool purchase unit price is mandatory and must be non-negative.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.ToolPurchaseValueOutOfRange.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Derived tool purchase quantity, price, or amount exceeds supported range or precision.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ItemRetired.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is retired; reactivate it before recording tool purchases.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.RecordStockAdjustmentAsync),
            expectedOperationId: "InventoryItems_RecordStockAdjustment",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    InventoryItemValidationCodes.RowVersionRequired,
                    InventoryItemValidationCodes.RowVersionInvalidFormat,
                    InventoryItemValidationCodes.PhysicalQuantityRequired,
                    InventoryItemValidationCodes.PhysicalQuantityOutOfRange,
                    InventoryItemValidationCodes.ReasonRequired,
                    InventoryItemValidationCodes.ReasonInvalidValue,
                    InventoryItemValidationCodes.NoteTooLong,
                    InventoryItemValidationCodes.NoteRequiredForOtherReason);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only consumable materials can record stock adjustments.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.AdjustmentValueOutOfRange.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Derived stock adjustment quantity or amount exceeds supported range or precision.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.AdjustmentNoChange.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Physical count equals the recorded on-hand quantity; no adjustment is needed.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ItemRetired.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is retired; reactivate it before recording stock adjustments.");
            });

        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.RecordToolStatusChangeAsync),
            expectedOperationId: "InventoryItems_RecordToolStatusChange",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-uow-concurrency");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest, ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.IdRequired,
                    InventoryItemValidationCodes.RowVersionRequired,
                    InventoryItemValidationCodes.RowVersionInvalidFormat,
                    InventoryItemValidationCodes.QuantityRequired,
                    InventoryItemValidationCodes.QuantityOutOfRange,
                    InventoryItemValidationCodes.FromStatusRequired,
                    InventoryItemValidationCodes.FromStatusInvalidValue,
                    InventoryItemValidationCodes.ToStatusRequired,
                    InventoryItemValidationCodes.ToStatusInvalidValue,
                    InventoryItemValidationCodes.NoteTooLong);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidItemType.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Only reusable tools can record tool status changes.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InvalidTransition.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested tool status transition is not supported.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.InsufficientSourcePool.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The source status pool does not have enough quantity for the requested transition.");
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest, InventoryItemErrors.ToolStatusValueOutOfRange.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Tool status pool quantity exceeds supported range or precision.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound, InventoryItemErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode, "The inventory item was not found or does not belong to the orchard.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict, InventoryItemErrors.ItemRetired.Code,
                    ErrorPayloadLocation.ErrorCode, "The inventory item is retired; reactivate it before recording tool status changes.");
            });

        // InventoryItems_CreateLocalMaterial
        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.CreateLocalMaterialAsync),
            expectedOperationId: "InventoryItems_CreateLocalMaterial",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.ItemNameRequired,
                    InventoryItemValidationCodes.ItemNameTooLong,
                    InventoryItemValidationCodes.StockUnitIdRequired,
                    InventoryItemValidationCodes.ConversionFactorRequired,
                    InventoryItemValidationCodes.ConversionFactorPositive,
                    InventoryItemValidationCodes.ConversionFactorOutOfRange,
                    InventoryItemValidationCodes.ConversionFactorPrecisionInvalid,
                    InventoryItemValidationCodes.PurchasePackageUnitIdInvalidValue,
                    InventoryItemValidationCodes.ConversionFactorRequiresPackageUnit);
                mapping.AddOperationError(
                    StatusCodes.Status400BadRequest,
                    InventoryItemErrors.InvalidPackageSize.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The purchase package unit equals the stock unit while the conversion factor is not 1.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The stock unit or the purchase package unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    InventoryItemErrors.StockUnitInactiveCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The stock unit is inactive and cannot be selected.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    InventoryItemErrors.PackageUnitInactive.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "The purchase package unit is inactive and cannot be selected.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    InventoryItemErrors.DuplicateName.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Another active inventory item of this orchard already has this name.");
            });

        // InventoryItems_CreateLocalTool
        ForAction<InventoryItemsController>(
            nameof(InventoryItemsController.CreateLocalToolAsync),
            expectedOperationId: "InventoryItems_CreateLocalTool",
            configure: mapping =>
            {
                mapping.ApplyProfile("common-model-binding-body");
                mapping.ApplyProfile("common-validation-behaviour");
                mapping.ApplyProfile("common-auth-challenge");
                mapping.ApplyProfile("common-authz-forbid");
                mapping.ApplyProfile("common-content-negotiation");
                mapping.AddOperationErrors(
                    StatusCodes.Status400BadRequest,
                    ErrorPayloadLocation.ValidationErrorItem,
                    InventoryItemValidationCodes.OrchardIdRequired,
                    InventoryItemValidationCodes.ItemNameRequired,
                    InventoryItemValidationCodes.ItemNameTooLong,
                    InventoryItemValidationCodes.StockUnitIdRequired);
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    MemberOrchardErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The member orchard was not found or does not belong to the authenticated owner.");
                mapping.AddOperationError(
                    StatusCodes.Status404NotFound,
                    UnitErrors.NotFoundCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The requested unit does not exist.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    InventoryItemErrors.StockUnitInactiveCode,
                    ErrorPayloadLocation.ErrorCode,
                    "The stock unit is inactive and cannot be selected.");
                mapping.AddOperationError(
                    StatusCodes.Status409Conflict,
                    InventoryItemErrors.DuplicateName.Code,
                    ErrorPayloadLocation.ErrorCode,
                    "Another active inventory item of this orchard already has this name.");
            });
    }
}

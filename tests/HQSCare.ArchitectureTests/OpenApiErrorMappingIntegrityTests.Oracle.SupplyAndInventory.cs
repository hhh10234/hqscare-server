using HQSCare.Api.Controllers;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    private static Dictionary<string, ExpectedOperationSpec> CreateSupplyAndInventoryOracle() => new()
    {
        ["SupplierDeliveries_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplierDeliveriesController),
            ActionMethodName = nameof(SupplierDeliveriesController.GetPagedAsync),
            OperationId = "SupplierDeliveries_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InputCampaign.NotFound", "errorCode")
                ],
            }
        },

        ["SupplierDeliveries_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplierDeliveriesController),
            ActionMethodName = nameof(SupplierDeliveriesController.GetByIdAsync),
            OperationId = "SupplierDeliveries_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("SupplierDelivery.NotFound", "errorCode")
                ],
            }
        },

        ["SupplierDeliveries_GetLinesPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplierDeliveriesController),
            ActionMethodName = nameof(SupplierDeliveriesController.GetLinesPagedAsync),
            OperationId = "SupplierDeliveries_GetLinesPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("SupplierDelivery.NotFound", "errorCode")
                ],
            }
        },

        ["SupplierDeliveries_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplierDeliveriesController),
            ActionMethodName = nameof(SupplierDeliveriesController.CreateAsync),
            OperationId = "SupplierDeliveries_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InputCampaign.Body.InvalidValue", "validationErrorItem"),
                    ("InputCampaign.Body.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignId.Required", "validationErrorItem"),
                    ("InputCampaign.CampaignNotReadyForPurchase", "errorCode"),
                    ("InputCampaign.DeliveryDate.Required", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.InvalidFormat", "validationErrorItem"),
                    ("InputCampaign.ExpectedVersion.Required", "validationErrorItem"),
                    ("SupplierDelivery.CampaignItemId.Required", "validationErrorItem"),
                    ("SupplierDelivery.DeliveryReference.Required", "validationErrorItem"),
                    ("SupplierDelivery.DeliveryReference.TooLong", "validationErrorItem"),
                    ("SupplierDelivery.ExcessDeliveryNoteRequired", "errorCode"),
                    ("SupplierDelivery.ExcessReceiptConfirmationRequired", "errorCode"),
                    ("SupplierDelivery.InvalidPriorReceivedQuantity", "errorCode"),
                    ("SupplierDelivery.Lines.Duplicate", "validationErrorItem"),
                    ("SupplierDelivery.Lines.InvalidValue", "validationErrorItem"),
                    ("SupplierDelivery.Lines.OutOfRange", "validationErrorItem"),
                    ("SupplierDelivery.Lines.Required", "validationErrorItem"),
                    ("SupplierDelivery.Note.TooLong", "validationErrorItem"),
                    ("SupplierDelivery.ReceivedQuantity.OutOfRange", "validationErrorItem"),
                    ("SupplierDelivery.ReceivedQuantity.Required", "validationErrorItem"),
                    ("SupplierDelivery.ReceivedQuantityMustBePositive", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("CampaignItem.NotFound", "errorCode"),
                    ("InputCampaign.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },

        ["InventoryItems_CorrectReceiptPrice"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.CorrectReceiptPriceAsync),
            OperationId = "InventoryItems_CorrectReceiptPrice",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("InventoryItem.ItemId.Required", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.PackagePrice.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.Reason.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ReceiptValueOutOfRange", "errorCode"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("InventoryItem.NotFound", "errorCode"),
                    ("InventoryItem.ReceiptNotFound", "errorCode"),
                    ("MemberOrchard.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.ReceiptCorrectionLocked", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["InventoryItems_CreateLocalMaterial"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.CreateLocalMaterialAsync),
            OperationId = "InventoryItems_CreateLocalMaterial",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.ItemName.Required", "validationErrorItem"),
                    ("InventoryItem.ItemName.TooLong", "validationErrorItem"),
                    ("InventoryItem.StockUnitId.Required", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.Required", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.Positive", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.PrecisionInvalid", "validationErrorItem"),
                    ("InventoryItem.PurchasePackageUnitId.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.RequiresPackageUnit", "validationErrorItem"),
                    ("InventoryItem.InvalidPackageSize", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("InventoryItem.StockUnitInactive", "errorCode"),
                    ("InventoryItem.PackageUnitInactive", "errorCode"),
                    ("InventoryItem.DuplicateName", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["InventoryItems_CreateLocalTool"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.CreateLocalToolAsync),
            OperationId = "InventoryItems_CreateLocalTool",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.ItemName.Required", "validationErrorItem"),
                    ("InventoryItem.ItemName.TooLong", "validationErrorItem"),
                    ("InventoryItem.StockUnitId.Required", "validationErrorItem"),
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("InventoryItem.StockUnitInactive", "errorCode"),
                    ("InventoryItem.DuplicateName", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["InventoryItems_GetItems"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.GetItemsAsync),
            OperationId = "InventoryItems_GetItems",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("InventoryItem.ItemType.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.Status.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.SortBy.InvalidValue", "validationErrorItem"),
                    ("Common.SortDirection.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },

        ["InventoryItems_GetItem"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.GetItemAsync),
            OperationId = "InventoryItems_GetItem",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ]
            }
        },

        ["InventoryItems_GetMovements"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.GetMovementsAsync),
            OperationId = "InventoryItems_GetMovements",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.FromDate.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.ToDate.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.ToDate.BeforeFromDate", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ]
            }
        },

        ["InventoryItems_CreateItem"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.CreateItemAsync),
            OperationId = "InventoryItems_CreateItem",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.ItemType.Required", "validationErrorItem"),
                    ("InventoryItem.ItemType.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ItemName.Required", "validationErrorItem"),
                    ("InventoryItem.ItemName.TooLong", "validationErrorItem"),
                    ("InventoryItem.StockUnitId.Required", "validationErrorItem"),
                    ("InventoryItem.InputProductId.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.PurchasePackageUnitId.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.RequiresPackageUnit", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.InvalidPackageSize", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode"),
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("ProductUnit.InvalidConfiguration", "errorCode"),
                    ("InventoryItem.StockUnitInactive", "errorCode"),
                    ("InventoryItem.InputProductInactive", "errorCode"),
                    ("InventoryItem.ProductAlreadyMapped", "errorCode"),
                    ("InventoryItem.PackageUnitInactive", "errorCode"),
                    ("InventoryItem.DuplicateName", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["InventoryItems_UpdateItem"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.UpdateItemAsync),
            OperationId = "InventoryItems_UpdateItem",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("InventoryItem.ItemName.Required", "validationErrorItem"),
                    ("InventoryItem.ItemName.TooLong", "validationErrorItem"),
                    ("InventoryItem.StockUnitId.Required", "validationErrorItem"),
                    ("InventoryItem.InputProductId.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.PurchasePackageUnitId.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ConversionFactor.RequiresPackageUnit", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.InvalidPackageSize", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode"),
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("ProductUnit.InvalidConfiguration", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.ItemRetired", "errorCode"),
                    ("InventoryItem.UnitCannotBeChanged", "errorCode"),
                    ("InventoryItem.StockUnitInactive", "errorCode"),
                    ("InventoryItem.InputProductInactive", "errorCode"),
                    ("InventoryItem.ProductAlreadyMapped", "errorCode"),
                    ("InventoryItem.ConversionFactorLocked", "errorCode"),
                    ("InventoryItem.PackageUnitInactive", "errorCode"),
                    ("InventoryItem.DuplicateName", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["InventoryItems_UpdateItemStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.UpdateItemStatusAsync),
            OperationId = "InventoryItems_UpdateItemStatus",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("InventoryItem.IsActive.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.AlreadyActive", "errorCode"),
                    ("InventoryItem.AlreadyRetired", "errorCode"),
                    ("InventoryItem.DuplicateName", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["InventoryItems_RecordMaterialReceipt"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.RecordMaterialReceiptAsync),
            OperationId = "InventoryItems_RecordMaterialReceipt",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("InventoryItem.ReceivedAt.Required", "validationErrorItem"),
                    ("InventoryItem.ReceivedAt.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.PackageQuantity.Required", "validationErrorItem"),
                    ("InventoryItem.PackageQuantity.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.PackagePrice.Required", "validationErrorItem"),
                    ("InventoryItem.PackagePrice.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.SourceType.Required", "validationErrorItem"),
                    ("InventoryItem.SourceType.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.Note.TooLong", "validationErrorItem"),
                    ("InventoryItem.PackageUnitId.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.PackageUnitId.Required", "validationErrorItem"),
                    ("InventoryItem.QuantityPerPackage.Required", "validationErrorItem"),
                    ("InventoryItem.QuantityPerPackage.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.InvalidConversionFactor", "errorCode"),
                    ("InventoryItem.InvalidReceiptPrice", "errorCode"),
                    ("InventoryItem.ReceiptValueOutOfRange", "errorCode"),
                    ("InventoryItem.InvalidPackageSize", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("ProductUnit.InvalidConfiguration", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.ItemRetired", "errorCode"),
                    ("InventoryItem.PackageUnitInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["InventoryItems_RecordToolPurchase"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.RecordToolPurchaseAsync),
            OperationId = "InventoryItems_RecordToolPurchase",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("InventoryItem.PurchasedAt.Required", "validationErrorItem"),
                    ("InventoryItem.PurchasedAt.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.Quantity.Required", "validationErrorItem"),
                    ("InventoryItem.Quantity.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.Amount.Required", "validationErrorItem"),
                    ("InventoryItem.Amount.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.Note.TooLong", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.InvalidToolQuantity", "errorCode"),
                    ("InventoryItem.InvalidToolPrice", "errorCode"),
                    ("InventoryItem.ToolPurchaseValueOutOfRange", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.ItemRetired", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["InventoryItems_RecordStockAdjustment"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.RecordStockAdjustmentAsync),
            OperationId = "InventoryItems_RecordStockAdjustment",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("InventoryItem.PhysicalQuantity.Required", "validationErrorItem"),
                    ("InventoryItem.PhysicalQuantity.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.Reason.Required", "validationErrorItem"),
                    ("InventoryItem.Reason.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.Note.TooLong", "validationErrorItem"),
                    ("InventoryItem.Note.RequiredForOtherReason", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.AdjustmentValueOutOfRange", "errorCode"),
                    ("InventoryItem.AdjustmentNoChange", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.ItemRetired", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["InventoryItems_RecordToolStatusChange"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(InventoryItemsController),
            ActionMethodName = nameof(InventoryItemsController.RecordToolStatusChangeAsync),
            OperationId = "InventoryItems_RecordToolStatusChange",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("InventoryItem.OrchardId.Required", "validationErrorItem"),
                    ("InventoryItem.Id.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.Required", "validationErrorItem"),
                    ("InventoryItem.RowVersion.InvalidFormat", "validationErrorItem"),
                    ("InventoryItem.Quantity.Required", "validationErrorItem"),
                    ("InventoryItem.Quantity.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.FromStatus.Required", "validationErrorItem"),
                    ("InventoryItem.FromStatus.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.ToStatus.Required", "validationErrorItem"),
                    ("InventoryItem.ToStatus.InvalidValue", "validationErrorItem"),
                    ("InventoryItem.Note.TooLong", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode"),
                    ("InventoryItem.InvalidTransition", "errorCode"),
                    ("InventoryItem.InsufficientSourcePool", "errorCode"),
                    ("InventoryItem.ToolStatusValueOutOfRange", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("InventoryItem.ItemRetired", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["OperationalExpenses_Void"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OperationalExpensesController),
            ActionMethodName = nameof(OperationalExpensesController.VoidAsync),
            OperationId = "OperationalExpenses_Void",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("OperationalExpense.Id.Required", "validationErrorItem"),
                    ("OperationalExpense.OrchardId.Required", "validationErrorItem"),
                    ("OperationalExpense.Reason.Invalid", "validationErrorItem"),
                    ("OperationalExpense.RowVersion.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("OperationalExpense.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["OperationalExpenses_Correct"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OperationalExpensesController),
            ActionMethodName = nameof(OperationalExpensesController.CorrectAsync),
            OperationId = "OperationalExpenses_Correct",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("OperationalExpense.Amount.OutOfRange", "validationErrorItem"),
                    ("OperationalExpense.Category.InvalidValue", "validationErrorItem"),
                    ("OperationalExpense.ExpenseDate.Required", "validationErrorItem"),
                    ("OperationalExpense.Id.Required", "validationErrorItem"),
                    ("OperationalExpense.Note.TooLong", "validationErrorItem"),
                    ("OperationalExpense.OrchardId.Required", "validationErrorItem"),
                    ("OperationalExpense.Reason.Invalid", "validationErrorItem"),
                    ("OperationalExpense.RowVersion.Invalid", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("OperationalExpense.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["OperationalExpenses_GetList"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OperationalExpensesController),
            ActionMethodName = nameof(OperationalExpensesController.GetListAsync),
            OperationId = "OperationalExpenses_GetList",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OperationalExpense.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("OperationalExpense.FromDate.OutOfRange", "validationErrorItem"),
                    ("OperationalExpense.ToDate.OutOfRange", "validationErrorItem"),
                    ("OperationalExpense.ToDate.BeforeFromDate", "validationErrorItem"),
                    ("OperationalExpense.Category.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode")
                ]
            }
        },

        ["OperationalExpenses_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OperationalExpensesController),
            ActionMethodName = nameof(OperationalExpensesController.GetByIdAsync),
            OperationId = "OperationalExpenses_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OperationalExpense.OrchardId.Required", "validationErrorItem"),
                    ("OperationalExpense.Id.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("OperationalExpense.NotFound", "errorCode")
                ]
            }
        },

        ["OperationalExpenses_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OperationalExpensesController),
            ActionMethodName = nameof(OperationalExpensesController.CreateAsync),
            OperationId = "OperationalExpenses_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OperationalExpense.OrchardId.Required", "validationErrorItem"),
                    ("OperationalExpense.ExpenseDate.Required", "validationErrorItem"),
                    ("OperationalExpense.Amount.Required", "validationErrorItem"),
                    ("OperationalExpense.Amount.OutOfRange", "validationErrorItem"),
                    ("OperationalExpense.Category.Required", "validationErrorItem"),
                    ("OperationalExpense.Category.InvalidValue", "validationErrorItem"),
                    ("OperationalExpense.Note.TooLong", "validationErrorItem"),
                    ("OperationalExpense.RelatedCareTaskId.InvalidValue", "validationErrorItem"),
                    ("OperationalExpense.RelatedZoneId.InvalidValue", "validationErrorItem"),
                    ("OperationalExpense.RelatedCropSeasonId.InvalidValue", "validationErrorItem"),
                    ("OperationalExpense.RelatedTarget.MultipleNotAllowed", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("CareTask.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("CropSeason.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("OperationalExpense.RelatedCareTaskCancelled", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["OperationalCostSummary_Get"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OperationalCostSummaryController),
            ActionMethodName = nameof(OperationalCostSummaryController.GetAsync),
            OperationId = "OperationalCostSummary_Get",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("OperationalCostSummary.OrchardId.Required", "validationErrorItem"),
                    ("OperationalCostSummary.Scope.Required", "validationErrorItem"),
                    ("OperationalCostSummary.Scope.InvalidValue", "validationErrorItem"),
                    ("OperationalCostSummary.TargetId.InvalidValue", "validationErrorItem"),
                    ("OperationalCostSummary.FromDate.Required", "validationErrorItem"),
                    ("OperationalCostSummary.ToDate.Required", "validationErrorItem"),
                    ("OperationalCostSummary.FromDate.OutOfRange", "validationErrorItem"),
                    ("OperationalCostSummary.ToDate.OutOfRange", "validationErrorItem"),
                    ("OperationalCostSummary.ToDate.BeforeFromDate", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("CareTask.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("CropSeason.NotFound", "errorCode")
                ]
            }
        },

        ["MaterialConsumption_Get"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(MaterialConsumptionController),
            ActionMethodName = nameof(MaterialConsumptionController.GetAsync),
            OperationId = "MaterialConsumption_Get",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("MaterialConsumption.OrchardId.Required", "validationErrorItem"),
                    ("MaterialConsumption.CropSeasonId.InvalidValue", "validationErrorItem"),
                    ("MaterialConsumption.ZoneId.InvalidValue", "validationErrorItem"),
                    ("MaterialConsumption.InventoryItemId.InvalidValue", "validationErrorItem"),
                    ("MaterialConsumption.FromDate.OutOfRange", "validationErrorItem"),
                    ("MaterialConsumption.ToDate.OutOfRange", "validationErrorItem"),
                    ("MaterialConsumption.ToDate.BeforeFromDate", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("InventoryItem.InvalidItemType", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("MemberOrchard.NotFound", "errorCode"),
                    ("CropSeason.NotFound", "errorCode"),
                    ("Zone.NotFound", "errorCode"),
                    ("InventoryItem.NotFound", "errorCode")
                ]
            }
        },

        ["SupplementaryRequests_Correct"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplementaryRequestsController),
            ActionMethodName = nameof(SupplementaryRequestsController.CorrectAsync),
            OperationId = "SupplementaryRequests_Correct",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("SupplementaryRequest.Field.InvalidValue", "validationErrorItem"),
                    ("SupplementaryRequest.DeliveryDeadline.ExceedsExpiry", "validationErrorItem"),
                    ("SupplementaryRequest.QuantityExceedsRemaining", "errorCode")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("OutputContract.NotFound", "errorCode"),
                    ("SupplementaryRequest.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("OutputContract.ContractAlreadyCompleted", "errorCode"),
                    ("OutputContract.ContractNotOpen", "errorCode"),
                    ("SupplementaryRequest.AlreadyClosed", "errorCode"),
                    ("SupplementaryRequest.EditHasDeliveries", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["SupplementaryRequests_Close"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplementaryRequestsController),
            ActionMethodName = nameof(SupplementaryRequestsController.CloseAsync),
            OperationId = "SupplementaryRequests_Close",
            HasRequestBody = true,
            Profiles = ["common-auth-challenge", "common-authz-forbid", "common-content-negotiation", "common-model-binding-body", "common-uow-concurrency", "common-validation-behaviour"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("SupplementaryRequest.Field.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [404] =
                [
                    ("OutputContract.NotFound", "errorCode"),
                    ("SupplementaryRequest.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("OutputContract.ContractAlreadyCompleted", "errorCode"),
                    ("OutputContract.ContractNotOpen", "errorCode"),
                    ("SupplementaryRequest.AlreadyClosed", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ],
            }
        },
        ["SupplementaryRequests_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplementaryRequestsController),
            ActionMethodName = nameof(SupplementaryRequestsController.CreateAsync),
            OperationId = "SupplementaryRequests_Create",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OutputContract.Id.Required", "validationErrorItem"), ("ContractItem.Id.Required", "validationErrorItem"), ("SupplementaryRequest.Field.Required", "validationErrorItem"), ("SupplementaryRequest.Field.InvalidValue", "validationErrorItem"), ("SupplementaryRequest.DeliveryDeadline.ExceedsExpiry", "validationErrorItem"),
                    ("SupplementaryRequest.QuantityExceedsRemaining", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OutputContract.NotFound", "errorCode"), ("MemberOrchard.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("MemberOrchard.NotAvailableForSupply", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["SupplementaryRequests_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplementaryRequestsController),
            ActionMethodName = nameof(SupplementaryRequestsController.GetByIdAsync),
            OperationId = "SupplementaryRequests_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("SupplementaryRequest.Field.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("SupplementaryRequest.NotFound", "errorCode")]
            }
        },

        ["SupplementaryRequests_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplementaryRequestsController),
            ActionMethodName = nameof(SupplementaryRequestsController.GetPagedAsync),
            OperationId = "SupplementaryRequests_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"), ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },

        ["SupplyRequests_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController),
            ActionMethodName = nameof(SupplyRequestsController.CreateAsync),
            OperationId = "SupplyRequests_Create",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OutputContract.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RequestCode.Required", "validationErrorItem"), ("OrchardSupplyRequest.RequestCode.TooLong", "validationErrorItem"),
                    ("OrchardSupplyRequest.Notes.TooLong", "validationErrorItem"), ("OrchardSupplyRequest.Items.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.Items.InvalidValue", "validationErrorItem"), ("SupplyRequestItem.ResponseDeadline.ExceedsDelivery", "validationErrorItem"), ("SupplyRequestItem.DeliveryDeadlineExceedsContract", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OutputContract.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode"), ("OrchardSupplyRequest.CodeAlreadyExists", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["SupplyRequests_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController),
            ActionMethodName = nameof(SupplyRequestsController.UpdateAsync),
            OperationId = "SupplyRequests_Update",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RowVersion.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.InvalidValue", "validationErrorItem"),
                    ("OrchardSupplyRequest.Notes.TooLong", "validationErrorItem"), ("OrchardSupplyRequest.Items.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.Items.InvalidValue", "validationErrorItem"), ("SupplyRequestItem.ResponseDeadline.ExceedsDelivery", "validationErrorItem"), ("SupplyRequestItem.DeliveryDeadlineExceedsContract", "errorCode"),
                    ("OrchardSupplyRequest.InvalidStatusTransition", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OrchardSupplyRequest.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["SupplyRequests_Delete"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController),
            ActionMethodName = nameof(SupplyRequestsController.DeleteAsync),
            OperationId = "SupplyRequests_Delete",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RowVersion.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.InvalidValue", "validationErrorItem"),
                    ("OrchardSupplyRequest.InvalidStatusTransition", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OrchardSupplyRequest.NotFound", "errorCode")],
                [409] = [("Common.ConcurrencyConflict", "errorCode")]
            }
        },

        ["SupplyRequests_Publish"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController),
            ActionMethodName = nameof(SupplyRequestsController.PublishAsync),
            OperationId = "SupplyRequests_Publish",
            HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RowVersion.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.InvalidValue", "validationErrorItem"),
                    ("OrchardSupplyRequest.InvalidStatusTransition", "errorCode"), ("OrchardSupplyRequest.ResponseDeadlineExpired", "errorCode"),
                    ("SupplyRequestItem.MemberPurchasePriceRequired", "errorCode"), ("SupplyRequestItem.DeliveryDeadlineExceedsContract", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")], [404] = [("OrchardSupplyRequest.NotFound", "errorCode")],
                [409] = [("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")], [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["SupplyRequests_Change"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController), ActionMethodName = nameof(SupplyRequestsController.ChangeAsync),
            OperationId = "SupplyRequests_Change", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RowVersion.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.InvalidValue", "validationErrorItem"),
                    ("OrchardSupplyRequest.Reason.Required", "validationErrorItem"), ("OrchardSupplyRequest.Reason.TooLong", "validationErrorItem"),
                    ("OrchardSupplyRequest.Items.Required", "validationErrorItem"), ("OrchardSupplyRequest.Items.InvalidValue", "validationErrorItem"),
                    ("OrchardSupplyRequest.InvalidStatusTransition", "errorCode"), ("OrchardSupplyRequest.NoChanges", "errorCode"),
                    ("SupplyRequestItem.ResponseDeadlineNotExtended", "errorCode"), ("SupplyRequestItem.ResponseDeadlineInPast", "errorCode"),
                    ("SupplyRequestItem.ResponseDeadlineExceedsDelivery", "errorCode"), ("SupplyRequestItem.DowngradedPriceInvalid", "errorCode"), ("SupplyRequestItem.ServiceFeeInvalid", "errorCode"),
                    ("SupplyRequestItem.DeliveryDeadlineInPast", "errorCode"), ("SupplyRequestItem.DeliveryDeadlineExceedsContract", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OrchardSupplyRequest.NotFound", "errorCode"), ("SupplyRequestItem.NotFound", "errorCode")],
                [409] = [("OrchardSupplyRequest.AlreadyClosed", "errorCode"),
                    ("OutputContract.ContractAlreadyCompleted", "errorCode"), ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["SupplyRequests_Close"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController), ActionMethodName = nameof(SupplyRequestsController.CloseAsync),
            OperationId = "SupplyRequests_Close", HasRequestBody = true,
            Profiles = ["common-content-negotiation", "common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidJsonFormat", "validationErrorItem"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem"),
                    ("OrchardSupplyRequest.RowVersion.Required", "validationErrorItem"), ("OrchardSupplyRequest.RowVersion.InvalidValue", "validationErrorItem"),
                    ("OrchardSupplyRequest.Reason.Required", "validationErrorItem"), ("OrchardSupplyRequest.Reason.TooLong", "validationErrorItem"),
                    ("OrchardSupplyRequest.InvalidStatusTransition", "errorCode")],
                [401] = [("Auth.Unauthorized", "errorCode")], [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OrchardSupplyRequest.NotFound", "errorCode")],
                [409] = [("OrchardSupplyRequest.AlreadyClosed", "errorCode"), ("OutputContract.ContractAlreadyCompleted", "errorCode"),
                    ("OutputContract.ContractNotOpen", "errorCode"), ("Common.ConcurrencyConflict", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["SupplyRequests_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController),
            ActionMethodName = nameof(SupplyRequestsController.GetByIdAsync),
            OperationId = "SupplyRequests_GetById",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"), ("OrchardSupplyRequest.Id.Required", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("OrchardSupplyRequest.NotFound", "errorCode")]
            }
        },

        ["SupplyRequests_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(SupplyRequestsController),
            ActionMethodName = nameof(SupplyRequestsController.GetPagedAsync),
            OperationId = "SupplyRequests_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] = [("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("OrchardSupplyRequest.Status.InvalidValue", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },

        ["OrchardSupplyContributions_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(OrchardSupplyContributionsController),
            ActionMethodName = nameof(OrchardSupplyContributionsController.GetPagedAsync),
            OperationId = "OrchardSupplyContributions_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"), ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"), ("Common.Validation", "validationErrorItem"),
                    ("ContractItem.Id.Required", "validationErrorItem"), ("MemberOrchard.OrchardId.Required", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"), ("Common.PageSize.OutOfRange", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("MemberOrchard.NotFound", "errorCode")]
            }
        },
    };
}

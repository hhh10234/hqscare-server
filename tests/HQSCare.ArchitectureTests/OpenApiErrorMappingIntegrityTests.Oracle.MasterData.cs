using HQSCare.Api.Controllers;

namespace HQSCare.ArchitectureTests;

public partial class OpenApiErrorMappingIntegrityTests
{
    private static Dictionary<string, ExpectedOperationSpec> CreateMasterDataOracle() => new()
    {
        ["CropCatalog_GetFruitTypes"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropCatalogController),
            ActionMethodName = nameof(CropCatalogController.GetFruitTypesAsync),
            OperationId = "CropCatalog_GetFruitTypes",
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
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("CropCatalog.FruitTypeId.Required", "validationErrorItem"),
                    ("CropCatalog.Status.InvalidValue", "validationErrorItem"),
                    ("CropCatalog.FilterScope.InvalidValue", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },

        ["CropCatalog_GetVarieties"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(CropCatalogController),
            ActionMethodName = nameof(CropCatalogController.GetVarietiesAsync),
            OperationId = "CropCatalog_GetVarieties",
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
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("CropCatalog.FruitTypeId.Required", "validationErrorItem"),
                    ("CropCatalog.Status.InvalidValue", "validationErrorItem"),
                    ("CropCatalog.FilterScope.InvalidValue", "validationErrorItem"),
                    ("CropCatalog.Cursor.InvalidValue", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },
        ["FruitTypes_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.GetPagedAsync),
            OperationId = "FruitTypes_GetPaged",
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
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("FruitType.Status.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },

        ["FruitTypes_GetNameOptions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.GetNameOptionsAsync),
            OperationId = "FruitTypes_GetNameOptions",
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
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("FruitType.Status.InvalidValue", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },

        ["FruitTypes_CreateByName"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.CreateByNameAsync),
            OperationId = "FruitTypes_CreateByName",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("FruitType.Name.Required", "validationErrorItem"),
                    ("FruitType.Name.TooLong", "validationErrorItem"),
                    ("FruitType.Name.InvalidUnicode", "validationErrorItem"),
                    ("FruitType.Description.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [409] = [("Common.UniqueConstraintViolation", "errorCode"), ("FruitType.NameAlreadyExists", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["FruitTypes_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.GetByIdAsync),
            OperationId = "FruitTypes_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("FruitType.Id.Required", "validationErrorItem")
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
                    ("FruitType.NotFound", "errorCode")
                ]
            }
        },

        ["FruitTypes_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.CreateAsync),
            OperationId = "FruitTypes_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("FruitType.Name.Required", "validationErrorItem"),
                    ("FruitType.Name.TooLong", "validationErrorItem"),
                    ("FruitType.Name.InvalidUnicode", "validationErrorItem"),
                    ("FruitType.Description.TooLong", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("FruitType.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["FruitTypes_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.UpdateAsync),
            OperationId = "FruitTypes_Update",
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
                    ("FruitType.Id.Required", "validationErrorItem"),
                    ("FruitType.Name.Required", "validationErrorItem"),
                    ("FruitType.Name.TooLong", "validationErrorItem"),
                    ("FruitType.Name.InvalidUnicode", "validationErrorItem"),
                    ("FruitType.Description.TooLong", "validationErrorItem"),
                    ("FruitType.RowVersion.Required", "validationErrorItem"),
                    ("FruitType.RowVersion.InvalidFormat", "validationErrorItem")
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
                    ("FruitType.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("FruitType.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["FruitTypes_UpdateStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(FruitTypesController),
            ActionMethodName = nameof(FruitTypesController.UpdateStatusAsync),
            OperationId = "FruitTypes_UpdateStatus",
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
                    ("FruitType.Id.Required", "validationErrorItem"),
                    ("FruitType.IsActive.Required", "validationErrorItem"),
                    ("FruitType.RowVersion.Required", "validationErrorItem"),
                    ("FruitType.RowVersion.InvalidFormat", "validationErrorItem")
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
                    ("FruitType.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("FruitType.AlreadyActive", "errorCode"),
                    ("FruitType.AlreadyInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Varieties_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.GetPagedAsync),
            OperationId = "Varieties_GetPaged",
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
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("Variety.Status.InvalidValue", "validationErrorItem"),
                    ("Variety.FruitTypeId.Required", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },

        ["Varieties_GetNameOptions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.GetNameOptionsAsync),
            OperationId = "Varieties_GetNameOptions",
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
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("Variety.Status.InvalidValue", "validationErrorItem"),
                    ("Variety.FruitTypeId.Required", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },

        ["Varieties_CreateByName"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.CreateByNameAsync),
            OperationId = "Varieties_CreateByName",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Variety.FruitTypeId.Required", "validationErrorItem"),
                    ("Variety.Name.Required", "validationErrorItem"),
                    ("Variety.Name.TooLong", "validationErrorItem"),
                    ("Variety.Name.InvalidUnicode", "validationErrorItem"),
                    ("Variety.Description.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] = [("FruitType.NotFound", "errorCode")],
                [409] = [("Common.UniqueConstraintViolation", "errorCode"), ("Variety.NameAlreadyExists", "errorCode")],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Varieties_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.GetByIdAsync),
            OperationId = "Varieties_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Variety.Id.Required", "validationErrorItem")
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
                    ("Variety.NotFound", "errorCode")
                ]
            }
        },

        ["Varieties_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.CreateAsync),
            OperationId = "Varieties_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Variety.FruitTypeId.Required", "validationErrorItem"),
                    ("Variety.Name.Required", "validationErrorItem"),
                    ("Variety.Name.TooLong", "validationErrorItem"),
                    ("Variety.Name.InvalidUnicode", "validationErrorItem"),
                    ("Variety.Description.TooLong", "validationErrorItem")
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
                    ("FruitType.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("Variety.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Varieties_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.UpdateAsync),
            OperationId = "Varieties_Update",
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
                    ("Variety.Id.Required", "validationErrorItem"),
                    ("Variety.Name.Required", "validationErrorItem"),
                    ("Variety.Name.TooLong", "validationErrorItem"),
                    ("Variety.Name.InvalidUnicode", "validationErrorItem"),
                    ("Variety.Description.TooLong", "validationErrorItem"),
                    ("Variety.RowVersion.Required", "validationErrorItem"),
                    ("Variety.RowVersion.InvalidFormat", "validationErrorItem")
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
                    ("Variety.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Variety.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Varieties_UpdateStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(VarietiesController),
            ActionMethodName = nameof(VarietiesController.UpdateStatusAsync),
            OperationId = "Varieties_UpdateStatus",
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
                    ("Variety.Id.Required", "validationErrorItem"),
                    ("Variety.IsActive.Required", "validationErrorItem"),
                    ("Variety.RowVersion.Required", "validationErrorItem"),
                    ("Variety.RowVersion.InvalidFormat", "validationErrorItem")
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
                    ("Variety.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Variety.AlreadyActive", "errorCode"),
                    ("Variety.AlreadyInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Units_GetPaged"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.GetPagedAsync),
            OperationId = "Units_GetPaged",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Unit.InputProductId.Invalid", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("Unit.Status.InvalidValue", "validationErrorItem")
                ],
                [401] =
                [
                    ("Auth.Unauthorized", "errorCode")
                ],
                [403] =
                [
                    ("Auth.Forbidden", "errorCode")
                ]
            }
        },

        ["Units_GetById"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.GetByIdAsync),
            OperationId = "Units_GetById",
            HasRequestBody = false,
            Profiles = ["common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Unit.Id.Required", "validationErrorItem")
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
                    ("Unit.NotFound", "errorCode")
                ]
            }
        },

        ["Units_Create"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.CreateAsync),
            OperationId = "Units_Create",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Unit.InputProductLinks.NullItem", "validationErrorItem"),
                    ("Unit.InputProductLinks.Duplicate", "validationErrorItem"),
                    ("Unit.InputProductId.Required", "validationErrorItem"),
                    ("Unit.IsStockUnit.Required", "validationErrorItem"),
                    ("Unit.IsPurchaseUnit.Required", "validationErrorItem"),
                    ("Unit.IsDefaultPurchase.Required", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Unit.Code.Required", "validationErrorItem"),
                    ("Unit.Code.TooLong", "validationErrorItem"),
                    ("Unit.Name.Required", "validationErrorItem"),
                    ("Unit.Name.TooLong", "validationErrorItem"),
                    ("Unit.Description.TooLong", "validationErrorItem")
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
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("ProductUnit.InvalidConfiguration", "errorCode"),
                    ("ProductUnit.Inactive", "errorCode"),
                    ("ProductUnit.InUse", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("Unit.CodeAlreadyExists", "errorCode"),
                    ("Unit.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Units_GetNameOptions"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.GetNameOptionsAsync),
            OperationId = "Units_GetNameOptions",
            HasRequestBody = false,
            Profiles = ["common-model-binding-query", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Unit.InputProductId.Invalid", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Common.PageNumber.OutOfRange", "validationErrorItem"),
                    ("Common.PageSize.OutOfRange", "validationErrorItem"),
                    ("Common.SearchTerm.TooLong", "validationErrorItem"),
                    ("Unit.Status.InvalidValue", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")]
            }
        },

        ["Units_CreateByName"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.CreateByNameAsync),
            OperationId = "Units_CreateByName",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-unique-constraint", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Unit.InputProductLinks.NullItem", "validationErrorItem"),
                    ("Unit.InputProductLinks.Duplicate", "validationErrorItem"),
                    ("Unit.InputProductId.Required", "validationErrorItem"),
                    ("Unit.IsStockUnit.Required", "validationErrorItem"),
                    ("Unit.IsPurchaseUnit.Required", "validationErrorItem"),
                    ("Unit.IsDefaultPurchase.Required", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Unit.Name.Required", "validationErrorItem"),
                    ("Unit.Name.TooLong", "validationErrorItem"),
                    ("Unit.Description.TooLong", "validationErrorItem")
                ],
                [401] = [("Auth.Unauthorized", "errorCode")],
                [403] = [("Auth.Forbidden", "errorCode")],
                [404] =
                [
                    ("InputProduct.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("ProductUnit.InvalidConfiguration", "errorCode"),
                    ("ProductUnit.Inactive", "errorCode"),
                    ("ProductUnit.InUse", "errorCode"),
                    ("Common.UniqueConstraintViolation", "errorCode"),
                    ("Unit.CodeAlreadyExists", "errorCode"),
                    ("Unit.NameAlreadyExists", "errorCode")
                ],
                [415] = [("Common.UnsupportedMediaType", "errorCode")]
            }
        },

        ["Units_Update"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.UpdateAsync),
            OperationId = "Units_Update",
            HasRequestBody = true,
            Profiles = ["common-model-binding-body", "common-validation-behaviour", "common-auth-challenge", "common-authz-forbid", "common-uow-concurrency", "common-content-negotiation"],
            StatusErrors = new()
            {
                [400] =
                [
                    ("Unit.InputProductLinks.NullItem", "validationErrorItem"),
                    ("Unit.InputProductLinks.Duplicate", "validationErrorItem"),
                    ("Unit.InputProductId.Required", "validationErrorItem"),
                    ("Unit.IsStockUnit.Required", "validationErrorItem"),
                    ("Unit.IsPurchaseUnit.Required", "validationErrorItem"),
                    ("Unit.IsDefaultPurchase.Required", "validationErrorItem"),
                    ("Common.ValidationFailed", "errorCode"),
                    ("Common.InvalidJsonFormat", "validationErrorItem"),
                    ("Common.InvalidInputType", "validationErrorItem"),
                    ("Common.InvalidInput", "validationErrorItem"),
                    ("Common.Validation", "validationErrorItem"),
                    ("Unit.Id.Required", "validationErrorItem"),
                    ("Unit.Name.Required", "validationErrorItem"),
                    ("Unit.Name.TooLong", "validationErrorItem"),
                    ("Unit.Description.TooLong", "validationErrorItem"),
                    ("Unit.RowVersion.Required", "validationErrorItem"),
                    ("Unit.RowVersion.InvalidFormat", "validationErrorItem")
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
                    ("InputProduct.NotFound", "errorCode"),
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("ProductUnit.InvalidConfiguration", "errorCode"),
                    ("ProductUnit.Inactive", "errorCode"),
                    ("ProductUnit.InUse", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Unit.NameAlreadyExists", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },

        ["Units_UpdateStatus"] = new ExpectedOperationSpec
        {
            ControllerType = typeof(UnitsController),
            ActionMethodName = nameof(UnitsController.UpdateStatusAsync),
            OperationId = "Units_UpdateStatus",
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
                    ("Unit.Id.Required", "validationErrorItem"),
                    ("Unit.IsActive.Required", "validationErrorItem"),
                    ("Unit.RowVersion.Required", "validationErrorItem"),
                    ("Unit.RowVersion.InvalidFormat", "validationErrorItem")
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
                    ("Unit.NotFound", "errorCode")
                ],
                [409] =
                [
                    ("ProductUnit.InUse", "errorCode"),
                    ("Common.ConcurrencyConflict", "errorCode"),
                    ("Unit.AlreadyActive", "errorCode"),
                    ("Unit.AlreadyInactive", "errorCode")
                ],
                [415] =
                [
                    ("Common.UnsupportedMediaType", "errorCode")
                ]
            }
        },
    };
}

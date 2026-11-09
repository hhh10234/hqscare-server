using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace HQSCare.Api.OpenApi;

internal sealed class OpenApiProfileSchemaTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        if (document.Components?.Schemas == null)
        {
            return Task.CompletedTask;
        }

        if (document.Components.Schemas.TryGetValue("UpdateProfileCommand", out var cmdSchemaObj) &&
            cmdSchemaObj is OpenApiSchema cmdSchema)
        {
            cmdSchema.Properties ??= new Dictionary<string, IOpenApiSchema>();

            cmdSchema.Properties["rowVersion"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = "byte",
                Description = "Base64-encoded concurrency token"
            };

            cmdSchema.Required ??= new HashSet<string>();
            cmdSchema.Required.Add("fullName");
            cmdSchema.Required.Add("rowVersion");
            cmdSchema.Required.Remove("phoneNumber");
        }

        foreach (var schemaName in new[] { "RequestRecoveryEmailChangeCommand", "ConfirmRecoveryEmailChangeCommand" })
        {
            if (document.Components.Schemas.TryGetValue(schemaName, out var schemaObj) && schemaObj is OpenApiSchema schema)
            {
                schema.Properties ??= new Dictionary<string, IOpenApiSchema>();
                schema.Properties["email"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Format = "email",
                    MaxLength = HQSCare.Domain.Entities.User.MaxEmailLength
                };
                schema.Properties["rowVersion"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Format = "byte",
                    Description = "Base64-encoded concurrency token from the current profile; request a new code after the profile changes."
                };
                schema.Required ??= new HashSet<string>();
                schema.Required.UnionWith(["email", "rowVersion"]);
                if (schemaName == "ConfirmRecoveryEmailChangeCommand")
                {
                    schema.Properties["code"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Pattern = "^[0-9]{6}$",
                        MinLength = 6,
                        MaxLength = 6,
                        WriteOnly = true
                    };
                    schema.Required.Add("code");
                }
            }
        }

        if (document.Components.Schemas.TryGetValue("UpdateOrchardOwnerRequest", out var orchardOwnerSchemaObj) &&
            orchardOwnerSchemaObj is OpenApiSchema orchardOwnerSchema)
        {
            orchardOwnerSchema.Properties ??= new Dictionary<string, IOpenApiSchema>();

            orchardOwnerSchema.Properties["rowVersion"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = "byte",
                Description = "Base64-encoded concurrency token"
            };

            orchardOwnerSchema.Required ??= new HashSet<string>();
            orchardOwnerSchema.Required.Add("fullName");
            orchardOwnerSchema.Required.Add("phoneNumber");
            orchardOwnerSchema.Required.Add("email");
            orchardOwnerSchema.Properties["email"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = "email",
                MaxLength = HQSCare.Domain.Entities.User.MaxEmailLength
            };
            orchardOwnerSchema.Required.Add("rowVersion");
        }

        if (document.Components.Schemas.TryGetValue("ToggleOrchardOwnerStatusRequest", out var statusSchemaObj) &&
            statusSchemaObj is OpenApiSchema statusSchema)
        {
            statusSchema.Properties ??= new Dictionary<string, IOpenApiSchema>();
            statusSchema.Properties["isActive"] = new OpenApiSchema { Type = JsonSchemaType.Boolean };
            statusSchema.Properties["rowVersion"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = "byte",
                Description = "Base64-encoded concurrency token"
            };
            statusSchema.Required ??= new HashSet<string>();
            statusSchema.Required.Add("isActive");
            statusSchema.Required.Remove("reason");
            statusSchema.Properties["reason"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String | JsonSchemaType.Null,
                MaxLength = 500,
                Description = "Required when isActive is false; optional when activating an account."
            };
            statusSchema.Required.Add("rowVersion");
        }

        if (document.Components.Schemas.TryGetValue("ResetOrchardOwnerAccessRequest", out var resetSchemaObj) &&
            resetSchemaObj is OpenApiSchema resetSchema)
        {
            resetSchema.Properties ??= new Dictionary<string, IOpenApiSchema>();
            resetSchema.Properties["identityVerified"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Boolean,
                Description = "Must be true after the representative verifies the owner's identity."
            };
            resetSchema.Properties["reason"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                MinLength = 1,
                MaxLength = 500
            };
            resetSchema.Properties["rowVersion"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = "byte",
                Description = "Base64-encoded concurrency token"
            };
            resetSchema.Required ??= new HashSet<string>();
            resetSchema.Required.UnionWith(["identityVerified", "reason", "rowVersion"]);
        }

        if (document.Components.Schemas.TryGetValue("UserProfileDto", out var dtoSchemaObj) &&
            dtoSchemaObj is OpenApiSchema dtoSchema)
        {
            dtoSchema.Properties ??= new Dictionary<string, IOpenApiSchema>();

            dtoSchema.Properties["rowVersion"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = "byte",
                Description = "Base64-encoded concurrency token"
            };

            dtoSchema.Properties["mustChangePassword"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Boolean,
                ReadOnly = true,
                Description = "Indicates whether the user must change password before accessing restricted resources."
            };

            dtoSchema.Properties["orchardId"] = new OpenApiSchema
            {
                ReadOnly = true,
                Type = JsonSchemaType.String | JsonSchemaType.Null,
                Format = "uuid"
            };

            dtoSchema.Properties["orchardName"] = new OpenApiSchema
            {
                ReadOnly = true,
                Type = JsonSchemaType.String | JsonSchemaType.Null
            };

            dtoSchema.Properties["orchardAddress"] = new OpenApiSchema
            {
                ReadOnly = true,
                Type = JsonSchemaType.String | JsonSchemaType.Null,
                Description = "Read-only physical address of the associated member orchard, if any."
            };

            dtoSchema.Required ??= new HashSet<string>();
            dtoSchema.Required.Add("id");
            dtoSchema.Required.Add("username");
            dtoSchema.Required.Add("email");
            dtoSchema.Required.Add("fullName");
            dtoSchema.Required.Add("role");
            dtoSchema.Required.Add("rowVersion");
        }

        return Task.CompletedTask;
    }
}

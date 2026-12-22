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

        if (document.Components.Schemas.TryGetValue("UpdateProfileRequest", out var cmdSchemaObj) &&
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

        foreach (var schemaName in new[] { "RequestRecoveryEmailChangeRequest", "ConfirmRecoveryEmailChangeRequest" })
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
                if (schemaName == "ConfirmRecoveryEmailChangeRequest")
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

        foreach (var schemaName in new[] { "RequestEmailVerificationRequest", "ConfirmEmailVerificationRequest" })
        {
            if (document.Components.Schemas.TryGetValue(schemaName, out var schemaObj) && schemaObj is OpenApiSchema schema)
            {
                schema.Properties ??= new Dictionary<string, IOpenApiSchema>();
                schema.Properties["rowVersion"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Format = "byte",
                    Description = "Base64-encoded concurrency token from the current profile; request a new code after the profile changes."
                };
                schema.Required ??= new HashSet<string>();
                schema.Required.Add("rowVersion");
                if (schemaName == "ConfirmEmailVerificationRequest")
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
            orchardOwnerSchema.Required.Remove("email");
            orchardOwnerSchema.Properties.Remove("email");
            orchardOwnerSchema.Required.Add("rowVersion");
        }

        if (document.Components.Schemas.TryGetValue("RequestOrchardOwnerEmailChangeRequest", out var emailChangeSchemaObj) &&
            emailChangeSchemaObj is OpenApiSchema emailChangeSchema)
        {
            emailChangeSchema.Properties ??= new Dictionary<string, IOpenApiSchema>();
            emailChangeSchema.Properties["email"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = "email",
                MaxLength = HQSCare.Domain.Entities.User.MaxEmailLength,
                Description = "New email; a code is sent here and the owner must confirm it via /api/account/recovery-email/confirm."
            };
            emailChangeSchema.Properties["reason"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                MinLength = 1,
                MaxLength = 500
            };
            emailChangeSchema.Properties["rowVersion"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = "byte",
                Description = "Base64-encoded concurrency token of the orchard owner"
            };
            emailChangeSchema.Required ??= new HashSet<string>();
            emailChangeSchema.Required.UnionWith(["email", "reason", "rowVersion"]);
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
            statusSchema.Properties["reason"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                MinLength = 1,
                MaxLength = 500,
                Description = "Required for both activation and deactivation; must not be blank."
            };
            statusSchema.Required.Add("reason");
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

        if (document.Components.Schemas.TryGetValue("UserProfileResponse", out var dtoSchemaObj) &&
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

            dtoSchema.Properties["emailVerified"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Boolean,
                ReadOnly = true,
                Description = "True when the current email has been proven by a mailbox code; cleared whenever the email changes."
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
            dtoSchema.Required.Add("emailVerified");
        }

        return Task.CompletedTask;
    }
}

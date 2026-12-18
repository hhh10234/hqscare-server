using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class OpenApiProfileSchemaTransformerTests
{
    private static readonly string[] _resetRequired = ["identityVerified", "reason", "rowVersion"];
    private static readonly string[] _statusRequired = ["isActive", "reason", "rowVersion"];
    private static readonly string[] _updateOwnerRequired = ["fullName", "phoneNumber", "rowVersion"];
    private static readonly string[] _emailChangeRequired = ["email", "reason", "rowVersion"];

    private static IOpenApiDocumentTransformer CreateTransformer()
    {
        var type = typeof(HQSCare.Api.AssemblyMarker).Assembly.GetType(
            "HQSCare.Api.OpenApi.OpenApiProfileSchemaTransformer", throwOnError: true)!;
        return (IOpenApiDocumentTransformer)Activator.CreateInstance(type, nonPublic: true)!;
    }

    [Test]
    public async Task Transform_ResetAccessRequest_RequiresIdentityReasonAndBase64Version()
    {
        var request = new OpenApiSchema();
        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents
            {
                Schemas = new Dictionary<string, IOpenApiSchema>
                {
                    ["ResetOrchardOwnerAccessRequest"] = request
                }
            }
        };

        await CreateTransformer().TransformAsync(document, null!, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(request.Required, Is.EquivalentTo(_resetRequired));
            Assert.That(request.Properties!["identityVerified"].Type, Is.EqualTo(JsonSchemaType.Boolean));
            Assert.That(request.Properties["reason"].Type, Is.EqualTo(JsonSchemaType.String));
            Assert.That(request.Properties["reason"].MaxLength, Is.EqualTo(500));
            Assert.That(request.Properties["rowVersion"].Type, Is.EqualTo(JsonSchemaType.String));
            Assert.That(request.Properties["rowVersion"].Format, Is.EqualTo("byte"));
        });
    }

    [Test]
    public async Task Transform_StatusRequest_RequiresReasonForBothDirections()
    {
        var request = new OpenApiSchema();
        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents
            {
                Schemas = new Dictionary<string, IOpenApiSchema>
                {
                    ["ToggleOrchardOwnerStatusRequest"] = request
                }
            }
        };

        await CreateTransformer().TransformAsync(document, null!, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(request.Required, Is.EquivalentTo(_statusRequired));
            Assert.That(request.Properties!["reason"].Type, Is.EqualTo(JsonSchemaType.String));
            Assert.That(request.Properties["reason"].MinLength, Is.EqualTo(1));
            Assert.That(request.Properties["reason"].MaxLength, Is.EqualTo(500));
        });
    }

    [Test]
    public async Task Transform_UserProfileDto_ExposesRequiredReadOnlyEmailVerified()
    {
        var profile = new OpenApiSchema();
        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents
            {
                Schemas = new Dictionary<string, IOpenApiSchema>
                {
                    ["UserProfileResponse"] = profile
                }
            }
        };

        await CreateTransformer().TransformAsync(document, null!, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(profile.Required, Does.Contain("emailVerified"));
            Assert.That(profile.Properties!["emailVerified"].Type, Is.EqualTo(JsonSchemaType.Boolean));
            Assert.That(profile.Properties["emailVerified"].ReadOnly, Is.True);
        });
    }

    [Test]
    public async Task Transform_OrchardOwnerRequests_KeepEmailOutOfUpdateAndRequireReasonForEmailChange()
    {
        var update = new OpenApiSchema { Required = new HashSet<string> { "email" } };
        var change = new OpenApiSchema();
        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents
            {
                Schemas = new Dictionary<string, IOpenApiSchema>
                {
                    ["UpdateOrchardOwnerRequest"] = update,
                    ["RequestOrchardOwnerEmailChangeRequest"] = change
                }
            }
        };

        await CreateTransformer().TransformAsync(document, null!, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(update.Required, Is.EquivalentTo(_updateOwnerRequired));
            Assert.That(update.Properties!.ContainsKey("email"), Is.False);
            Assert.That(change.Required, Is.EquivalentTo(_emailChangeRequired));
            Assert.That(change.Properties!["email"].Format, Is.EqualTo("email"));
            Assert.That(change.Properties["reason"].Type, Is.EqualTo(JsonSchemaType.String));
            Assert.That(change.Properties["reason"].MinLength, Is.EqualTo(1));
            Assert.That(change.Properties["reason"].MaxLength, Is.EqualTo(500));
            Assert.That(change.Properties["rowVersion"].Format, Is.EqualTo("byte"));
        });
    }
}

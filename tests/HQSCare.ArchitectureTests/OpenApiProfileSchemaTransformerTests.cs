using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class OpenApiProfileSchemaTransformerTests
{
    private static readonly string[] _resetRequired = ["identityVerified", "reason", "rowVersion"];
    private static readonly string[] _statusRequired = ["isActive", "rowVersion"];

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
    public async Task Transform_StatusRequest_KeepsReasonOptionalAndNullableForActivation()
    {
        var request = new OpenApiSchema { Required = new HashSet<string> { "reason" } };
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
            Assert.That(request.Properties!["reason"].Type, Is.EqualTo(JsonSchemaType.String | JsonSchemaType.Null));
            Assert.That(request.Properties["reason"].MaxLength, Is.EqualTo(500));
        });
    }
}

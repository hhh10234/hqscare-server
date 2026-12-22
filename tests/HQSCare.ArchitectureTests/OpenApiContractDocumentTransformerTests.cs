using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class OpenApiContractDocumentTransformerTests
{
    private static readonly string[] _scheduleRequiredFields = ["rowVersion", "executionDate", "targetScope", "executionMethod"];

    private static IOpenApiDocumentTransformer CreateTransformer()
    {
        var type = typeof(HQSCare.Api.AssemblyMarker).Assembly.GetType(
            "HQSCare.Api.OpenApi.OpenApiContractDocumentTransformer", throwOnError: true)!;
        return (IOpenApiDocumentTransformer)Activator.CreateInstance(type, nonPublic: true)!;
    }

    [Test]
    public async Task Transform_CareTaskEnums_KeepNullLocalToNullableProperties()
    {
        var targetScope = new OpenApiSchema { Enum = [JsonValue.Create("Zone"), null!] };
        var executionMethod = new OpenApiSchema { Enum = [JsonValue.Create("Personal"), null!] };
        var unrelatedEnum = new OpenApiSchema { Enum = [JsonValue.Create("Other"), null!] };
        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents
            {
                Schemas = new Dictionary<string, IOpenApiSchema>
                {
                    ["CareTaskTargetScope"] = targetScope,
                    ["CareTaskExecutionMethod"] = executionMethod,
                    ["UnrelatedEnum"] = unrelatedEnum
                }
            }
        };

        var scopeReference = new OpenApiSchemaReference("CareTaskTargetScope", document);
        var pendingScope = new OpenApiSchema
        {
            OneOf = [new OpenApiSchema { Type = JsonSchemaType.Null }, scopeReference]
        };
        document.Components.Schemas["CareTaskSummaryResponse"] = new OpenApiSchema
        {
            Properties = new Dictionary<string, IOpenApiSchema> { ["targetScope"] = pendingScope }
        };

        await CreateTransformer().TransformAsync(document, null!, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(targetScope.Enum!.Single().GetValue<string>(), Is.EqualTo("Zone"));
            Assert.That(executionMethod.Enum!.Single().GetValue<string>(), Is.EqualTo("Personal"));
            Assert.That(unrelatedEnum.Enum![1], Is.Null);
            Assert.That(pendingScope.OneOf![0].Type, Is.EqualTo(JsonSchemaType.Null));
            Assert.That(pendingScope.OneOf[1], Is.SameAs(scopeReference));
        });
    }

    [Test]
    public async Task Transform_ScheduleRequest_RequiresNonNullConcurrencyToken()
    {
        var token = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null };
        var request = new OpenApiSchema
        {
            Properties = new Dictionary<string, IOpenApiSchema> { ["rowVersion"] = token }
        };
        var document = new OpenApiDocument
        {
            Components = new OpenApiComponents
            {
                Schemas = new Dictionary<string, IOpenApiSchema> { ["ScheduleCareTaskRequest"] = request }
            }
        };

        await CreateTransformer().TransformAsync(document, null!, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(request.Required, Is.EquivalentTo(_scheduleRequiredFields));
            Assert.That(token.Type, Is.EqualTo(JsonSchemaType.String));
            Assert.That(token.Format, Is.EqualTo("byte"));
        });
    }
}

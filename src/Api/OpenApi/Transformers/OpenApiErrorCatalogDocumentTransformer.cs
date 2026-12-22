using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace HQSCare.Api.OpenApi;

internal sealed class OpenApiErrorCatalogDocumentTransformer : IOpenApiDocumentTransformer
{
    private static readonly JsonSerializerOptions _serializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        var allCodes = OpenApiErrorCatalogDiscovery.DiscoverAllCodes();
        var allProfiles = OpenApiCommonProfiles.GetProfiles();

        var rootCatalog = new
        {
            version = "1.0",
            codes = allCodes,
            profiles = allProfiles
        };

        var jsonString = JsonSerializer.Serialize(rootCatalog, _serializerOptions);

        var jsonNode = JsonNode.Parse(jsonString);
        if (jsonNode != null)
        {
            document.Extensions ??= new Dictionary<string, IOpenApiExtension>();
            document.Extensions["x-error-catalog"] = new JsonNodeExtension(jsonNode);
        }

        return Task.CompletedTask;
    }
}

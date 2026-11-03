using System.Text.Json;
using System.Text.Json.Serialization;

namespace HQSCare.Api.Controllers;

public sealed record UpdateMemberOrchardInformationRequest(
    string OrchardName,
    string Address,
    decimal? ApproximateArea,
    string? ContactInformation,
    byte[] RowVersion)
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalProperties { get; init; }

    [JsonIgnore]
    public bool BoundaryModificationRequested => AdditionalProperties?.Keys.Any(
        name => string.Equals(name, "boundaryPolygon", StringComparison.OrdinalIgnoreCase)) == true;
}

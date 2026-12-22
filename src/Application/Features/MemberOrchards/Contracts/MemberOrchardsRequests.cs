using System.Text.Json.Serialization;
using System.Text.Json;

namespace HQSCare.Application.Features.MemberOrchards.Contracts;

public sealed record RegisterMemberOrchardRequest(
    string OrchardName,
    string Address,
    decimal? ApproximateArea,
    string? ContactInformation,
    Guid TargetOwnerId);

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

public sealed record UpdateMemberOrchardStatusRequest(bool? IsActive, byte[] RowVersion, string? Reason = null);

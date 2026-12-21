using System.Text.Json.Serialization;

namespace HQSCare.Application.Features.CropSeasons.Contracts;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RenameCropSeasonRequest(string? SeasonName, string? RowVersion);

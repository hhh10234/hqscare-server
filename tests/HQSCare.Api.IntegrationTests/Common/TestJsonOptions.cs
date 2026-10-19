using System.Text.Json;

namespace HQSCare.Api.IntegrationTests.Common;

internal static class TestJsonOptions
{
    public static readonly JsonSerializerOptions CaseInsensitive = new()
    {
        PropertyNameCaseInsensitive = true,
    };
}

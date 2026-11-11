using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Common;

[TestFixture]
public sealed class IntegrationRedisEndpointTests
{
    [TestCase(null, "localhost:6379")]
    [TestCase("localhost:6379", "localhost:6379")]
    [TestCase("127.0.0.1:6380", "127.0.0.1:6380")]
    public void ResolveIntegrationRedisEndpoint_ApprovedSelection_ReturnsEndpoint(string? selection, string expected)
    {
        var endpoint = CustomWebApplicationFactory.ResolveIntegrationRedisEndpoint(selection);

        Assert.That(endpoint, Is.EqualTo(expected));
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("redis.example.com:6379")]
    [TestCase("127.0.0.1:6381")]
    [TestCase("127.0.0.1:6380,password=synthetic-test-value")]
    public void ResolveIntegrationRedisEndpoint_UnapprovedSelection_ThrowsWithoutEchoingInput(string selection)
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            CustomWebApplicationFactory.ResolveIntegrationRedisEndpoint(selection));

        Assert.That(exception!.Message, Is.EqualTo(
            "HQSCARE_TEST_REDIS_ENDPOINT must select an approved local integration test Redis endpoint."));
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using HQSCare.Api.IntegrationTests.Common;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public sealed class AccountOnboardingSqlProjectionIntegrationTests
{
    [Test]
    public async Task PagedOwnerAndAvailableOrchardReads_ExecuteBoundedSqlWithoutCredentialColumns()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var token = await client.GetAdminTokenAsync(factory);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        (string Route, string Table)[] cases =
        [
            ("/api/orchard-owners?pageNumber=2&pageSize=2", "[Users]"),
            ("/api/member-orchards/available?pageNumber=2&pageSize=2", "[MemberOrchards]")
        ];
        foreach (var (route, table) in cases)
        {
            lock (factory.PublicationInterceptor.ExecutedCommands)
            {
                factory.PublicationInterceptor.ExecutedCommands.Clear();
            }

            using var response = await client.GetAsync(route);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            string[] commands;
            lock (factory.PublicationInterceptor.ExecutedCommands)
            {
                commands = factory.PublicationInterceptor.ExecutedCommands.ToArray();
            }

            var paged = commands.Where(sql => sql.Contains(table, StringComparison.Ordinal)
                && sql.Contains("OFFSET", StringComparison.OrdinalIgnoreCase)).ToArray();
            Assert.That(paged, Has.Length.EqualTo(1), route);
            var sql = paged.Single();
            // COUNT(*) counts owned orchards; it is not a wildcard column projection.
            var projectionSql = Regex.Replace(sql, @"\bCOUNT(?:_BIG)?\s*\(\s*\*\s*\)", "COUNT(1)", RegexOptions.IgnoreCase);
            Assert.Multiple(() =>
            {
                Assert.That(sql, Does.Contain("ORDER BY"), route);
                Assert.That(sql, Does.Contain("FETCH NEXT"), route);
                Assert.That(projectionSql, Does.Not.Contain("*"), route);
                Assert.That(sql, Does.Not.Contain("PasswordHash"), route);
                Assert.That(sql, Does.Not.Contain("RefreshTokens"), route);
            });
            // Print command text only: no parameter values, credentials, tokens or contact data.
            await TestContext.Progress.WriteLineAsync($"SQL_PROJECTION_ROUTE={route}");
            await TestContext.Progress.WriteLineAsync(sql);
        }
    }
}

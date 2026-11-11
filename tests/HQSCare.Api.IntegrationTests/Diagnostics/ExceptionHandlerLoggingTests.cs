using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;
using Serilog.Core;
using Serilog.Events;

namespace HQSCare.Api.IntegrationTests.Diagnostics;

[TestFixture]
public class ExceptionHandlerLoggingTests
{
    private sealed class CrashingUserRepository : IUserRepository
    {
        public Task<User?> GetByIdAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<User?> GetByUsernameAsync(string normalizedUsername, CancellationToken ct = default) =>
            throw new InvalidOperationException("Simulated repository failure");
        public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> ExistsByUsernameAsync(string normalizedUsername, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> ExistsByEmailAsync(string normalizedEmail, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> ExistsByEmailAsync(string email, Guid? excludeUserId, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<bool> ExistsByPhoneNumberAsync(string phoneNumber, Guid? excludeUserId = null, CancellationToken ct = default) => throw new NotImplementedException();
        public Task AddAsync(User user, CancellationToken ct = default) => throw new NotImplementedException();
    }

    [Test]
    public async Task UnhandledException_EmitsStrictlyOneErrorLevelEvent_AndStrictlyOneExceptionEvent_WithTraceIdAndRequestName()
    {
        // Arrange
        var sink = new InMemoryLogSink();
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                services.RemoveAll<IUserRepository>();
                services.AddScoped<IUserRepository>(_ => new CrashingUserRepository());
            });
        });

        using var client = customFactory.CreateClient();

        var loginPayload = new
        {
            Identifier = "crash_test",
            Password = "Password123!"
        };

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login", loginPayload);

        // Assert HTTP response: 500 Internal Server Error, ProblemDetails format
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var problemJson = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problemJson, Is.Not.Null);
        var problemRoot = problemJson!.RootElement;
        Assert.That(problemRoot.GetProperty("status").GetInt32(), Is.EqualTo(500));
        Assert.That(problemRoot.GetProperty("errorCode").GetString(), Is.EqualTo("Common.UnexpectedError"));
        Assert.That(problemRoot.TryGetProperty("traceId", out var traceIdElement), Is.True);
        var responseTraceId = traceIdElement.GetString();
        Assert.That(responseTraceId, Is.Not.Null.And.Not.Empty);

        // Directive:
        // (a) strictly ONE event carrying an exception — the line from GlobalExceptionHandler, with TraceId and RequestName
        // (b) Serilog request summary event for HTTP 500 is at Error level, StatusCode 500, and does NOT carry an exception
        // (c) total number of Error-level events in the request is strictly 2
        var errorEvents = sink.Events
            .Where(e => e.Level >= LogEventLevel.Error)
            .ToList();

        var eventsWithException = sink.Events
            .Where(e => e.Exception is not null)
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(errorEvents, Has.Count.EqualTo(2),
                $"Expected strictly TWO events at Error level (GlobalExceptionHandler + request summary), but found {errorEvents.Count}: {string.Join(" | ", errorEvents.Select(e => $"[{e.Level}] {e.MessageTemplate.Text}"))}");

            Assert.That(eventsWithException, Has.Count.EqualTo(1),
                $"Expected strictly ONE event with Exception attached, but found {eventsWithException.Count}: {string.Join(" | ", eventsWithException.Select(e => $"[{e.Level}] {e.MessageTemplate.Text}"))}");
        });

        var exceptionEvent = eventsWithException[0];
        Assert.Multiple(() =>
        {
            Assert.That(exceptionEvent.Level, Is.EqualTo(LogEventLevel.Error), "The exception event must be logged at Error level.");
            Assert.That(exceptionEvent.Exception!.Message, Is.EqualTo("Simulated repository failure"));

            Assert.That(exceptionEvent.Properties.ContainsKey("TraceId"), Is.True, "Exception event must contain TraceId property.");
            var logTraceId = exceptionEvent.Properties["TraceId"].ToString().Trim('"');
            Assert.That(logTraceId, Is.EqualTo(responseTraceId), "TraceId in log event must match TraceId in ProblemDetails response.");

            Assert.That(exceptionEvent.Properties.ContainsKey("RequestName"), Is.True, "Exception event must contain RequestName property.");
            var logRequestName = exceptionEvent.Properties["RequestName"].ToString().Trim('"');
            Assert.That(logRequestName, Is.EqualTo("LoginCommand"), "RequestName in log event must equal 'LoginCommand'.");
        });

        var requestSummaryEvent = sink.Events.FirstOrDefault(e =>
            e.MessageTemplate.Text.Contains("HTTP {RequestMethod} {RequestPath} responded {StatusCode}"));

        Assert.That(requestSummaryEvent, Is.Not.Null, "Serilog request summary event must be present.");
        Assert.Multiple(() =>
        {
            Assert.That(requestSummaryEvent!.Level, Is.EqualTo(LogEventLevel.Error),
                "Serilog request summary event for 5xx response must be logged at Error level.");
            Assert.That(requestSummaryEvent.Exception, Is.Null,
                "Serilog request summary event must not carry an exception.");
            Assert.That(requestSummaryEvent.Properties.ContainsKey("StatusCode"), Is.True,
                "Request summary event must contain StatusCode property.");
            var statusCode = requestSummaryEvent.Properties["StatusCode"].ToString();
            Assert.That(statusCode, Is.EqualTo("500"),
                "StatusCode in request summary event must be 500.");
        });
    }
}

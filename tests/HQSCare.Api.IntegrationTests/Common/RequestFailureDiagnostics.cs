using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HQSCare.Api.Extensions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace HQSCare.Api.IntegrationTests.Common;

internal sealed class RequestFailureDiagnostics(
    IHttpContextAccessor httpContextAccessor,
    Func<HttpContext, bool> matchesRequest) : DbCommandInterceptor, IExceptionHandler
{
    private static readonly string[] GraphTables =
    [
        "CropSeasons", "MemberOrchards", "VarietyLifecycles", "LifecycleStages", "SeasonalStages", "CareActions",
        "SeasonalCarePlans", "CarePlanAdjustments", "CropSeasonStages", "ExpectedCares", "StageReviews",
        "Zones", "CareTasks", "PhiEvidenceDocuments", "PhiEvidenceRevisions", "ChangeHistories", "Notifications"
    ];

    private const string TimelineHeader = "X-Integration-Request-Timeline";
    private readonly ConcurrentDictionary<string, ConcurrentQueue<string>> _failures = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, RequestTimeline> _timelines = new(StringComparer.Ordinal);

    public static void Register(IServiceCollection services, Func<HttpContext, bool> matchesRequest)
    {
        services.AddSingleton(sp => new RequestFailureDiagnostics(
            sp.GetRequiredService<IHttpContextAccessor>(), matchesRequest));
        services.AddSingleton<IInterceptor>(sp => sp.GetRequiredService<RequestFailureDiagnostics>());
        services.Insert(0, ServiceDescriptor.Singleton<IExceptionHandler>(sp =>
            sp.GetRequiredService<RequestFailureDiagnostics>()));
    }

    public RequestTimeline TrackRequest(HttpRequestMessage request)
    {
        var id = Guid.NewGuid().ToString("N");
        var timeline = new RequestTimeline(() => _timelines.TryRemove(id, out _));
        _timelines[id] = timeline;
        request.Headers.Add(TimelineHeader, id);
        return timeline;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        RecordCommandTimeline(command, eventData, "started");
        return ValueTask.FromResult(result);
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
        CancellationToken cancellationToken = default)
    {
        RecordCommandTimeline(command, eventData, "reader opened");
        return ValueTask.FromResult(result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        RecordCommandTimeline(command, eventData, "started");
        return ValueTask.FromResult(result);
    }

    public override ValueTask<int> NonQueryExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        RecordCommandTimeline(command, eventData, "completed");
        return ValueTask.FromResult(result);
    }

    public override Task CommandCanceledAsync(
        DbCommand command, CommandEndEventData eventData, CancellationToken cancellationToken = default)
    {
        RecordCommandTimeline(command, eventData, "canceled");
        return Task.CompletedTask;
    }

    public override Task CommandFailedAsync(
        DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        if (httpContextAccessor.HttpContext is { } context && matchesRequest(context))
        {
            Record(context,
                $"{DescribeCommand(command, eventData)}, elapsed={eventData.Duration}. {DescribeException(eventData.Exception)}");
            RecordTimeline(context, $"SQL {eventData.CommandId} failed: {DescribeException(eventData.Exception)}.");
        }

        return Task.CompletedTask;
    }

    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (matchesRequest(httpContext))
        {
            Record(httpContext, $"Server exception: {DescribeException(exception)}{Environment.NewLine}{new StackTrace(exception, fNeedFileInfo: false)}");
            RecordTimeline(httpContext, $"Server exception: {DescribeException(exception)}.");
        }

        return ValueTask.FromResult(false);
    }

    public async Task<string> DescribeResponseAsync(HttpResponseMessage response)
    {
        var traceId = await ReadTraceIdAsync(response);
        return traceId is not null && _failures.TryRemove(traceId, out var failures)
            ? $"Response trace {traceId}{Environment.NewLine}{string.Join(Environment.NewLine, failures)}"
            : $"No server or SQL failure was captured for response trace {traceId ?? "unavailable"}.";
    }

    private static async Task<string?> ReadTraceIdAsync(HttpResponseMessage response)
    {
        if (response.Content.Headers.ContentType?.MediaType != "application/problem+json")
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("traceId", out var traceIdElement)
                || traceIdElement.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var traceId = traceIdElement.GetString();
            return traceId is { Length: > 0 and <= 64 }
                && traceId.All(static character => char.IsAsciiLetterOrDigit(character) || character is ':' or '-')
                    ? traceId
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void Record(HttpContext context, string failure) =>
        _failures.GetOrAdd(context.GetTraceId(), static _ => new()).Enqueue(failure);

    private void RecordCommandTimeline(DbCommand command, CommandEventData eventData, string milestone)
    {
        if (httpContextAccessor.HttpContext is { } context && FindTimeline(context) is { } timeline)
        {
            var details = milestone == "started" ? DescribeCommand(command, eventData) : $"SQL command {eventData.CommandId}";
            timeline.Mark($"Trace {context.GetTraceId()}: {details} {milestone}.");
        }
    }

    private void RecordTimeline(HttpContext context, string milestone) =>
        FindTimeline(context)?.Mark($"Trace {context.GetTraceId()}: {milestone}");

    private RequestTimeline? FindTimeline(HttpContext context) =>
        context.Request.Headers.TryGetValue(TimelineHeader, out var id)
            && _timelines.TryGetValue(id.ToString(), out var timeline) && matchesRequest(context)
            ? timeline
            : null;

    private static string DescribeCommand(DbCommand command, CommandEventData eventData)
    {
        var commandText = command.CommandText;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(commandText)));
        var tables = GraphTables.Where(table => commandText.Contains($"[{table}]", StringComparison.Ordinal));
        var name = commandText.StartsWith("SELECT 1 FROM CropSeasons WITH (UPDLOCK, HOLDLOCK)", StringComparison.Ordinal)
            ? "season lock"
            : "command";
        return $"SQL {name} {eventData.CommandId}, source={eventData.CommandSource}, method={eventData.ExecuteMethod}, "
            + $"hash={hash}, graph tables={string.Join(", ", tables)}";
    }

    private static string DescribeException(Exception exception)
    {
        var types = new List<string>();
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            types.Add(current is SqlException sqlException ? $"SqlException #{sqlException.Number}" : current.GetType().Name);
        }

        return string.Join(" -> ", types);
    }

    public sealed class RequestTimeline(Action stopTracking) : IDisposable
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly ConcurrentQueue<string> _milestones = new();

        public void Mark(string milestone) => _milestones.Enqueue($"+{_clock.ElapsedMilliseconds} ms {milestone}");

        public string Describe() => string.Join(Environment.NewLine, _milestones);

        public void Dispose() => stopTracking();
    }
}

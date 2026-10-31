using System.Reflection;
using HQSCare.Application.Common.Logging;
using Microsoft.Extensions.Logging;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class SecurityLogCatalogTests
{
    private static readonly (string EventName, int EventId, LogLevel Level)[] _expectedEvents =
    [
        ("LoginFailed", 9001, LogLevel.Warning),
        ("LoginLockedOut", 9002, LogLevel.Warning),
        ("LoginRejectedLockedOut", 9003, LogLevel.Warning),
        ("LoginRejectedInactive", 9004, LogLevel.Warning),
        ("LoginSucceeded", 9005, LogLevel.Information),
        ("RefreshTokenReused", 9006, LogLevel.Warning),
        ("UserRegistered", 9007, LogLevel.Information),
        ("PasswordChanged", 9008, LogLevel.Information),
        ("PasswordChangeRejected", 9009, LogLevel.Warning),
        ("UserStatusChanged", 9010, LogLevel.Information),
        ("UserDeleted", 9011, LogLevel.Information),
        ("AccessDenied", 9012, LogLevel.Warning),
        ("RateLimitRejected", 9013, LogLevel.Warning),
    ];

    [Test]
    public void Catalog_ContainsExactlyExpectedEvents_WithUniqueIdsAndLevels()
    {
        var methods = typeof(SecurityLogMessages)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Select(m => new
            {
                Method = m,
                Attr = m.GetCustomAttribute<LoggerMessageAttribute>()
            })
            .Where(x => x.Attr is not null)
            .ToList();

        Assert.That(methods, Has.Count.EqualTo(_expectedEvents.Length),
            $"Catalog must contain exactly {_expectedEvents.Length} [LoggerMessage] methods.");

        var discoveredEvents = methods.Select(x => (x.Attr!.EventName ?? x.Method.Name, x.Attr!.EventId, x.Attr!.Level)).ToList();

        // Unique EventIds
        var duplicateIds = discoveredEvents.GroupBy(x => x.EventId).Where(g => g.Count() > 1).ToList();
        Assert.That(duplicateIds, Is.Empty, "All EventIds in SecurityLogMessages must be unique.");

        // EventIds within [9001..9099]
        foreach (var item in discoveredEvents)
        {
            Assert.That(item.EventId, Is.InRange(9001, 9099),
                $"Event {item.Item1} EventId {item.EventId} must be within 9001–9099 range.");
        }

        // Unique EventNames
        var duplicateNames = discoveredEvents.GroupBy(x => x.Item1).Where(g => g.Count() > 1).ToList();
        Assert.That(duplicateNames, Is.Empty, "All EventNames in SecurityLogMessages must be unique.");

        // Match expected metadata
        foreach (var expected in _expectedEvents)
        {
            var match = discoveredEvents.FirstOrDefault(x => x.Item1 == expected.EventName);
            Assert.That(match, Is.Not.EqualTo(default((string, int, LogLevel))),
                $"Event '{expected.EventName}' must exist in catalog.");

            Assert.Multiple(() =>
            {
                Assert.That(match.EventId, Is.EqualTo(expected.EventId),
                    $"Event '{expected.EventName}' must have EventId {expected.EventId}.");
                Assert.That(match.Level, Is.EqualTo(expected.Level),
                    $"Event '{expected.EventName}' must have Level {expected.Level}.");
            });
        }
    }
}

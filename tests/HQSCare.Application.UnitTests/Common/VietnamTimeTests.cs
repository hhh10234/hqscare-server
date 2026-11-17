using HQSCare.Application.Common.Time;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class VietnamTimeTests
{
    [Test]
    public void GetVietnamToday_WhenUtcIs1700_ReturnsNextCalendarDay()
    {
        var timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 10, 28, 17, 0, 0, TimeSpan.Zero));

        var today = timeProvider.GetVietnamToday();

        Assert.That(today, Is.EqualTo(new DateOnly(2026, 10, 29)));
    }

    [Test]
    public void GetVietnamToday_WhenUtcIs165959_ReturnsSameCalendarDay()
    {
        var timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 10, 28, 16, 59, 59, TimeSpan.Zero));

        var today = timeProvider.GetVietnamToday();

        Assert.That(today, Is.EqualTo(new DateOnly(2026, 10, 28)));
    }

    [Test]
    public void GetVietnamToday_WhenUtcIsMidday_ReturnsSameCalendarDay()
    {
        var timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 10, 29, 10, 0, 0, TimeSpan.Zero));

        var today = timeProvider.GetVietnamToday();

        Assert.That(today, Is.EqualTo(new DateOnly(2026, 10, 29)));
    }

    [Test]
    public void GetStartOfVietnamDay_ReturnsUtcInstantOfVietnamMidnight()
    {
        var date = new DateOnly(2026, 11, 5);

        var startUtc = VietnamTime.GetStartOfVietnamDay(date);

        Assert.Multiple(() =>
        {
            Assert.That(startUtc, Is.EqualTo(new DateTimeOffset(2026, 11, 4, 17, 0, 0, TimeSpan.Zero)));
            Assert.That(startUtc.Offset, Is.EqualTo(TimeSpan.Zero));
        });
    }

    [Test]
    public void GetStartOfVietnamDay_DayAfterMaxSupportedDate_DoesNotThrow()
    {
        var date = new DateOnly(2100, 12, 31).AddDays(1);

        var startUtc = VietnamTime.GetStartOfVietnamDay(date);

        Assert.Multiple(() =>
        {
            Assert.That(startUtc, Is.EqualTo(new DateTimeOffset(2100, 12, 31, 17, 0, 0, TimeSpan.Zero)));
            Assert.That(startUtc.Offset, Is.EqualTo(TimeSpan.Zero));
        });
    }
}


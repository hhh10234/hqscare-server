using System.Text.Json;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NUnit.Framework;
using HQSCare.Application.Features.Plants.Common;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public sealed class PlantChangeHistoryTests
{
    [Test]
    public void InformationUpdate_RecordsOnlyChangedFieldsWithCanonicalPayloadAndActor()
    {
        var today = new DateOnly(2026, 11, 6);
        var originalDate = today.AddDays(-10);
        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), originalDate, today, "old").Value;
        var originalVariety = plant.VarietyId;
        plant.UpdateInformation(Guid.NewGuid(), originalDate.AddDays(1), null, today);
        var actor = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 11, 6, 0, 0, 0, TimeSpan.Zero);
        var history = PlantChangeHistory.InformationUpdate(plant, originalVariety, originalDate, "old", originalDate, actor, now, "192.0.2.1");
        using var oldValues = JsonDocument.Parse(history.OldValues!);
        using var newValues = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("VarietyId,PlantingDate,Notes,StatusEffectiveDate"));
            Assert.That(history.ChangedBy, Is.EqualTo(actor));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(now));
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ClientIp, Is.EqualTo("192.0.2.1"));
            Assert.That(oldValues.RootElement.GetProperty("plantingDate").GetString(), Is.EqualTo("2026-10-27"));
            Assert.That(newValues.RootElement.GetProperty("notes").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(newValues.RootElement.TryGetProperty("clientIp", out _), Is.False);
            Assert.That(newValues.RootElement.EnumerateObject().Count(), Is.EqualTo(4));
        });
    }
}

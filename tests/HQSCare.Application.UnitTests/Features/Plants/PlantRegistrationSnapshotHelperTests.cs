using System.Security.Cryptography;
using System.Text;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Commands.RegisterPlants;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public sealed class PlantRegistrationSnapshotHelperTests
{
    private static readonly Guid _orchardId = Guid.NewGuid();
    private static readonly Guid _varietyId = Guid.NewGuid();
    private static readonly DateOnly _plantingDate = new(2026, 11, 1);
    private static readonly DateOnly _effectiveDate = new(2026, 11, 1);

    [Test]
    public void IsValidTokenFormat_WithValid43CharUnpaddedBase64Url_ReturnsTrue()
    {
        var dummyBytes = new byte[32];
        RandomNumberGenerator.Fill(dummyBytes);
        var base64 = Convert.ToBase64String(dummyBytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');

        Assert.That(base64.Length, Is.EqualTo(43));
        Assert.That(PlantRegistrationSnapshotHelper.IsValidTokenFormat(base64), Is.True);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("abc")] // Too short
    [TestCase("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")] // Padded 44 chars
    [TestCase("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA+")] // '+' not allowed
    [TestCase("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/")] // '/' not allowed
    [TestCase("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA1")] // 44 chars
    public void IsValidTokenFormat_WithInvalidToken_ReturnsFalse(string? token)
    {
        Assert.That(PlantRegistrationSnapshotHelper.IsValidTokenFormat(token), Is.False);
    }

    [Test]
    public void ComputeToken_WithDifferentPositionOrder_ProducesIdenticalToken()
    {
        var pos1 = new PositionPlantClassificationDto(
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            "POS-01",
            IsOccupied: true,
            ActivePlantId: Guid.NewGuid(),
            ActivePlantRowVersion: [1, 2, 3],
            HasAnyHistory: true);

        var pos2 = new PositionPlantClassificationDto(
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            "POS-02",
            IsOccupied: false,
            ActivePlantId: null,
            ActivePlantRowVersion: null,
            HasAnyHistory: false);

        var tokenOrder1 = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _effectiveDate,
            null,
            null,
            [pos1, pos2]);

        var tokenOrder2 = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _effectiveDate,
            null,
            null,
            [pos2, pos1]);

        Assert.Multiple(() =>
        {
            Assert.That(tokenOrder1, Is.EqualTo(tokenOrder2));
            Assert.That(tokenOrder1.Length, Is.EqualTo(43));
            Assert.That(PlantRegistrationSnapshotHelper.IsValidTokenFormat(tokenOrder1), Is.True);
        });
    }

    [Test]
    public void GenerateCanonicalJsonBytes_ContainsExpectedVersionTagAndFields()
    {
        var pos = new PositionPlantClassificationDto(
            Guid.NewGuid(),
            "POS-01",
            IsOccupied: true,
            ActivePlantId: Guid.NewGuid(),
            ActivePlantRowVersion: [0, 0, 0, 1],
            HasAnyHistory: true);

        var jsonBytes = PlantRegistrationSnapshotHelper.GenerateCanonicalJsonBytes(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _effectiveDate,
            "   ",
            "  Some note  ",
            [pos]);

        var jsonString = Encoding.UTF8.GetString(jsonBytes);

        Assert.Multiple(() =>
        {
            Assert.That(jsonString, Does.Contain("\"version\":\"uc037-registration-v1\""));
            Assert.That(jsonString, Does.Contain($"\"orchardId\":\"{_orchardId:N}\""));
            Assert.That(jsonString, Does.Contain("\"mode\":\"SelectedPositions\""));
            Assert.That(jsonString, Does.Contain("\"rowTarget\":null"));
            Assert.That(jsonString, Does.Contain($"\"varietyId\":\"{_varietyId:N}\""));
            Assert.That(jsonString, Does.Contain("\"plantingDate\":\"2026-11-01\""));
            Assert.That(jsonString, Does.Contain("\"initialStatus\":1"));
            Assert.That(jsonString, Does.Contain("\"statusReason\":null")); // whitespace normalized to null
            Assert.That(jsonString, Does.Contain("\"notes\":\"Some note\"")); // trimmed
            Assert.That(jsonString, Does.Contain($"\"positionId\":\"{pos.PositionId:N}\""));
            Assert.That(jsonString, Does.Contain("\"isOccupied\":true"));
            Assert.That(jsonString, Does.Contain($"\"activePlantId\":\"{pos.ActivePlantId!.Value:N}\""));
            Assert.That(jsonString, Does.Contain("\"activePlantRowVersion\":\"AAAAAQ==\""));
        });
    }

    [Test]
    public void GenerateCanonicalJsonBytes_InAllEmptyMode_SerializesRowTarget()
    {
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();

        var jsonBytes = PlantRegistrationSnapshotHelper.GenerateCanonicalJsonBytes(
            _orchardId,
            RegisterPlantsRegistrationMode.AllEmptyInRow,
            zoneId,
            rowId,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _effectiveDate,
            null,
            null,
            []);

        var jsonString = Encoding.UTF8.GetString(jsonBytes);

        Assert.Multiple(() =>
        {
            Assert.That(jsonString, Does.Contain("\"mode\":\"AllEmptyInRow\""));
            Assert.That(jsonString, Does.Contain($"\"zoneId\":\"{zoneId:N}\""));
            Assert.That(jsonString, Does.Contain($"\"rowId\":\"{rowId:N}\""));
            Assert.That(jsonString, Does.Contain("\"positions\":[]"));
        });
    }

    [Test]
    public void ComputeToken_WithNormalizationEquivalentInputs_ProducesIdenticalTokens()
    {
        var pos = new PositionPlantClassificationDto(
            Guid.NewGuid(), "POS-01", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: [1, 2], HasAnyHistory: true);

        var token1 = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Dead,
            _effectiveDate,
            "  Fungus infection  ",
            "  Some note  ",
            [pos]);

        var token2 = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Dead,
            _effectiveDate,
            "Fungus infection",
            "Some note",
            [pos]);

        var tokenNullReason1 = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _effectiveDate,
            "   ",
            "   ",
            [pos]);

        var tokenNullReason2 = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _effectiveDate,
            null,
            null,
            [pos]);

        Assert.Multiple(() =>
        {
            Assert.That(token1, Is.EqualTo(token2));
            Assert.That(tokenNullReason1, Is.EqualTo(tokenNullReason2));
        });
    }

    [Test]
    public void ComputeToken_CollisionResistance_WithDelimitersQuotesAndSpecialCharacters()
    {
        var pos = new PositionPlantClassificationDto(
            Guid.NewGuid(), "POS-01", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false);

        var tokenNormal = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _effectiveDate,
            null,
            "Normal notes",
            [pos]);

        var tokenCrafted = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _effectiveDate,
            null,
            "Normal notes\",\"mode\":\"AllEmptyInRow",
            [pos]);

        var tokenQuotes = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _effectiveDate,
            null,
            "Notes with \"quotes\" and \\backslashes\\ and \nnewlines",
            [pos]);

        Assert.Multiple(() =>
        {
            Assert.That(tokenNormal, Is.Not.EqualTo(tokenCrafted));
            Assert.That(tokenNormal, Is.Not.EqualTo(tokenQuotes));
            Assert.That(tokenCrafted, Is.Not.EqualTo(tokenQuotes));
        });
    }

    [Test]
    public void ComputeToken_CollisionResistance_WithDistinctUnicodeStrings()
    {
        var pos = new PositionPlantClassificationDto(
            Guid.NewGuid(), "POS-01", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false);

        var tokenVietnamese1 = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _effectiveDate,
            null,
            "Cây giống Sầu riêng Ri6 Bến Tre",
            [pos]);

        var tokenVietnamese2 = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _effectiveDate,
            null,
            "Cây giống Sầu riêng Ri6 Đắk Lắk",
            [pos]);

        var tokenEmoji = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _effectiveDate,
            null,
            "🌱 Healthy sapling",
            [pos]);

        Assert.Multiple(() =>
        {
            Assert.That(tokenVietnamese1, Is.Not.EqualTo(tokenVietnamese2));
            Assert.That(tokenVietnamese1, Is.Not.EqualTo(tokenEmoji));
        });
    }

    [Test]
    public void ComputeToken_CollisionResistance_SpecificDelimiterAmbiguityPair()
    {
        // Specific regression test for delimiter collision ambiguity:
        // statusReason = "a;b", notes = "c" vs statusReason = "a", notes = "b;c"
        var pos = new PositionPlantClassificationDto(
            Guid.NewGuid(), "POS-01", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false);

        var tokenPair1 = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Dead,
            _effectiveDate,
            "a;b",
            "c",
            [pos]);

        var tokenPair2 = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Dead,
            _effectiveDate,
            "a",
            "b;c",
            [pos]);

        Assert.That(tokenPair1, Is.Not.EqualTo(tokenPair2),
            "Tokens must not collide for delimiter ambiguity pair (reason='a;b', notes='c' vs reason='a', notes='b;c').");
    }
}

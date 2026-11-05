using HQSCare.Application.Features.Orchards.Common;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards.Common;

[TestFixture]
public class PlantPositionSnapshotTokenGeneratorTests
{
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);
    private static readonly IReadOnlyList<ExistingPositionSnapshotItem> EmptyExisting = [];
    private static readonly IReadOnlyList<CandidatePositionSnapshotItem> EmptyCandidate = [];
    private static readonly IReadOnlyList<Guid> EmptySurplus = [];

    [Test]
    public void GenerateToken_ShouldProduce43CharacterBase64Url()
    {
        var line = Factory.CreateLineString([new Coordinate(0, 0), new Coordinate(10, 0)]);
        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Generate",
            5,
            line,
            [1, 2, 3, 4, 5, 6, 7, 8],
            [8, 7, 6, 5, 4, 3, 2, 1],
            EmptyExisting,
            EmptyCandidate,
            EmptySurplus);

        Assert.Multiple(() =>
        {
            Assert.That(token, Has.Length.EqualTo(43));
            Assert.That(PlantPositionSnapshotTokenGenerator.IsValidToken(token), Is.True);
            Assert.That(token.Contains('+'), Is.False);
            Assert.That(token.Contains('/'), Is.False);
            Assert.That(token.Contains('='), Is.False);
        });
    }

    [Test]
    public void GenerateToken_IdenticalInputs_ProducesIdenticalTokens()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var line = Factory.CreateLineString([new Coordinate(105.123456789, 10.987654321), new Coordinate(105.2, 10.9)]);
        var zoneRv = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var rowRv = new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 };

        var token1 = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Generate", 3, line, zoneRv, rowRv, EmptyExisting, EmptyCandidate, EmptySurplus);

        var token2 = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Generate", 3, line, zoneRv, rowRv, EmptyExisting, EmptyCandidate, EmptySurplus);

        Assert.That(token1, Is.EqualTo(token2));
    }

    [Test]
    public void GenerateToken_Sensitivity_ChangingParametersProducesDifferentTokens()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var line = Factory.CreateLineString([new Coordinate(0, 0), new Coordinate(10, 0)]);
        var zoneRv = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var rowRv = new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 };

        var baseToken = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Generate", 3, line, zoneRv, rowRv, EmptyExisting, EmptyCandidate, EmptySurplus);

        var differentCount = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Generate", 4, line, zoneRv, rowRv, EmptyExisting, EmptyCandidate, EmptySurplus);
        Assert.That(differentCount, Is.Not.EqualTo(baseToken));

        var differentMode = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Append", 3, line, zoneRv, rowRv, EmptyExisting, EmptyCandidate, EmptySurplus);
        Assert.That(differentMode, Is.Not.EqualTo(baseToken));

        var differentLine = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Generate", 3,
            Factory.CreateLineString([new Coordinate(0, 0), new Coordinate(11, 0)]),
            zoneRv, rowRv, EmptyExisting, EmptyCandidate, EmptySurplus);
        Assert.That(differentLine, Is.Not.EqualTo(baseToken));

        var differentZoneRv = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Generate", 3, line,
            [9, 9, 9, 9, 9, 9, 9, 9], rowRv, EmptyExisting, EmptyCandidate, EmptySurplus);
        Assert.That(differentZoneRv, Is.Not.EqualTo(baseToken));

        var differentRowRv = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Generate", 3, line, zoneRv,
            [9, 9, 9, 9, 9, 9, 9, 9], EmptyExisting, EmptyCandidate, EmptySurplus);
        Assert.That(differentRowRv, Is.Not.EqualTo(baseToken));
    }

    [Test]
    public void GenerateToken_CancellationRequested_ThrowsOperationCanceledException()
    {
        var line = Factory.CreateLineString([new Coordinate(0, 0), new Coordinate(10, 0)]);
        var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            PlantPositionSnapshotTokenGenerator.GenerateToken(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 5, line,
                new byte[8], new byte[8], EmptyExisting, EmptyCandidate, EmptySurplus, cts.Token));
    }

    [TestCase(null, false)]
    [TestCase("", false)]
    [TestCase("   ", false)]
    [TestCase("short-token", false)]
    [TestCase("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", true)] // 43 chars valid
    [TestCase("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA+", false)] // '+' invalid in base64url
    [TestCase("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/", false)] // '/' invalid in base64url
    public void IsValidToken_ValidatesCorrectly(string? token, bool expected)
    {
        Assert.That(PlantPositionSnapshotTokenGenerator.IsValidToken(token), Is.EqualTo(expected));
    }
}

using NUnit.Framework;
using TableSnapshot = HQSCare.Infrastructure.UnitTests.Repositories.CatalogCodeDropRetainedData.TableSnapshot;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class CatalogCodeDropRetainedDataTests
{
    private const string RowsTable = "PlantingRows";
    private static readonly Guid FirstId = new("10000000-0000-0000-0000-000000000001");
    private static readonly Guid SecondId = new("10000000-0000-0000-0000-000000000002");

    [Test]
    public void FindDifferences_WhenRetainedBytesMatchUnderTheSamePrimaryKey_ReturnsNoDifferences()
    {
        var before = NonemptySnapshot();
        var after = NonemptySnapshot();

        Assert.That(CatalogCodeDropRetainedData.FindDifferences(before, after), Is.Empty);
    }

    [Test]
    public void FindDifferences_WhenARowIsReplacedAtTheSameCount_ReportsBothPrimaryKeys()
    {
        var before = NonemptySnapshot();
        var after = NonemptySnapshot(SecondId);
        string[] expected = [$"Missing row: {RowsTable}/{FirstId:D}.", $"Unexpected row: {RowsTable}/{SecondId:D}."];

        Assert.That(CatalogCodeDropRetainedData.FindDifferences(before, after), Is.EquivalentTo(expected));
    }

    [TestCase("ZoneId", 0)]
    [TestCase("RowVersion", 1)]
    [TestCase("NormalizedNameKey", 2)]
    [TestCase("RowLineGeometry", 3)]
    [TestCase("RowName", 4)]
    public void FindDifferences_WhenARetainedValueChanges_ReportsPrimaryKeyAndColumn(string changedColumn, int ordinal)
    {
        var before = NonemptySnapshot();
        var after = NonemptySnapshot(changedOrdinal: ordinal);

        var differences = CatalogCodeDropRetainedData.FindDifferences(before, after);
        string[] expected = [$"Value changed: {RowsTable}/{FirstId:D}/{changedColumn}."];

        Assert.That(differences, Is.EqualTo(expected));
    }

    [Test]
    public void FindDifferences_WhenARetainedColumnIsLost_ReportsSchemaProjectionDrift()
    {
        var before = NonemptySnapshot();
        var after = NonemptySnapshot();
        var table = after[RowsTable];
        after[RowsTable] = table with { Columns = table.Columns[..^1] };

        string[] expected = [$"Retained columns changed: {RowsTable}."];
        Assert.That(CatalogCodeDropRetainedData.FindDifferences(before, after), Is.EqualTo(expected));
    }

    private static Dictionary<string, TableSnapshot> NonemptySnapshot(Guid? id = null, int? changedOrdinal = null)
    {
        string[] columns = ["ZoneId", "RowVersion", "NormalizedNameKey", "RowLineGeometry", "RowName"];
        byte[]?[] values = [FirstId.ToByteArray(), [0, 0, 0, 0, 0, 0, 0, 1], [0x61, 0, 1], [0xE6, 0x10, 0, 0], null];
        if (changedOrdinal is int ordinal)
        {
            values[ordinal] = ordinal switch
            {
                0 => SecondId.ToByteArray(),
                4 => [],
                _ => [.. values[ordinal]!, 0x01],
            };
        }

        return new Dictionary<string, TableSnapshot>(StringComparer.Ordinal)
        {
            [RowsTable] = new(columns, new Dictionary<Guid, byte[]?[]> { [id ?? FirstId] = values }),
        };
    }
}

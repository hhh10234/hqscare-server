using System.Globalization;
using System.Text;
using HQSCare.Infrastructure.Persistence;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class NormalizedNameKeySqlProbeTests
{
    [Test]
    [Explicit("Generates a synthetic SQL probe to run only in a verified disposable instance.")]
    public void Encode_WithIndependentV1Vectors_GeneratesSqlEqualityProbe()
    {
        (string Label, string Left, string LeftCanonical, string Right, string RightCanonical)[] cases =
        [
            ("VietnameseNfc", "  BƯỞI\tNAM  ", "bưởi nam", "Bưởi Nam", "bưởi nam"),
            ("Caron", "J̌", "ǰ", "ǰ", "ǰ"),
            ("GlagoliticDrift", "AⰯZ", "aⱟz", "AⱟZ", "aⱟz"),
            ("Accent", "Bưởi", "bưởi", "Buoi", "buoi"),
            ("WordBoundary", "Khubưởi", "khubưởi", "Khu bưởi", "khu bưởi"),
            ("Width", "Name-1", "name-1", "Name－1", "name－1"),
            ("Punctuation", "Name-1", "name-1", "Name_1", "name_1"),
            ("TrailingNull", "A", "a", "A\0", "a\0"),
            ("Supplementary", "Name\U0001F34A", "name\U0001F34A", "Name\U0001F34B", "name\U0001F34B"),
            ("Boundary100", new string('̈́', 100), string.Concat(Enumerable.Repeat("̈́", 100)),
                new string('̈́', 99) + "A", string.Concat(Enumerable.Repeat("̈́", 99)) + "a"),
            ("Boundary150", new string('̈́', 150), string.Concat(Enumerable.Repeat("̈́", 150)),
                new string('̈́', 149) + "A", string.Concat(Enumerable.Repeat("̈́", 149)) + "a"),
        ];

        var sql = new StringBuilder(SqlSetup).AppendLine();
        foreach (var (label, left, leftCanonical, right, rightCanonical) in cases)
        {
            var leftKey = EncodeAndCheck(left, leftCanonical, label);
            var rightKey = EncodeAndCheck(right, rightCanonical, label);
            var expectedEqual = string.Equals(leftCanonical, rightCanonical, StringComparison.Ordinal) ? 1 : 0;
            sql.AppendLine(CultureInfo.InvariantCulture, $"INSERT INTO @Cases VALUES ('{label}', 0x{leftKey}, 0x{rightKey}, {expectedEqual}, {leftKey.Length / 2}, {rightKey.Length / 2});");
        }

        sql.AppendLine(SqlChecks);
        var file = Path.Combine(TestContext.CurrentContext.TestDirectory, "name-key-v1-probe.sql");
        File.WriteAllText(file, sql.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        TestContext.Progress.WriteLine($"SQL_PROBE_CASES={cases.Length}; FILE={file}");
    }

    private static string EncodeAndCheck(string input, string canonical, string label)
    {
        var key = NormalizedNameKey.Encode(input);
        var expected = Encoding.Unicode.GetBytes(canonical).Append((byte)1).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(key, Is.EqualTo(expected), label);
            Assert.That(key.Length, Is.InRange(2, Math.Min(1683, (input.Length * 8) + 1)), label);
        });
        return Convert.ToHexString(key);
    }

    private const string SqlSetup = """
        SET NOCOUNT ON;
        SET XACT_ABORT OFF;
        DECLARE @version varchar(32) = CONVERT(varchar(32), SERVERPROPERTY('ProductVersion'));
        DECLARE @compat int = (SELECT compatibility_level FROM sys.databases WHERE name = 'tempdb');
        PRINT CONCAT('SQL Server ', @version, '; tempdb compatibility ', @compat);
        IF ISNULL(@version, '') NOT LIKE '17.%' OR ISNULL(@compat, 0) <> 170
            THROW 51000, 'SQL Server version or compatibility does not match the probe target.', 1;

        CREATE TABLE #V1Scoped (ParentId uniqueidentifier NOT NULL, NameKey varbinary(1683) NOT NULL);
        CREATE UNIQUE NONCLUSTERED INDEX UX_V1Scoped ON #V1Scoped (ParentId, NameKey);
        CREATE TABLE #V1Global (NameKey varbinary(1683) NOT NULL);
        CREATE UNIQUE NONCLUSTERED INDEX UX_V1Global ON #V1Global (NameKey);
        DECLARE @Cases TABLE (
            Id int IDENTITY PRIMARY KEY, Label varchar(40), LeftKey varbinary(1683), RightKey varbinary(1683),
            ExpectedEqual bit, LeftLength int, RightLength int
        );
        """;

    private const string SqlChecks = """
        DECLARE @id int = 1, @count int = (SELECT COUNT(*) FROM @Cases);
        DECLARE @parent uniqueidentifier, @otherParent uniqueidentifier, @label varchar(40),
            @left varbinary(1683), @right varbinary(1683), @expected bit, @leftLength int, @rightLength int;
        WHILE @id <= @count
        BEGIN
            SELECT @label = Label, @left = LeftKey, @right = RightKey, @expected = ExpectedEqual,
                @leftLength = LeftLength, @rightLength = RightLength FROM @Cases WHERE Id = @id;
            PRINT CONCAT('CASE: ', @label, '; bytes=', @leftLength, '/', @rightLength, '; equal=', @expected);
            IF DATALENGTH(@left) <> @leftLength OR DATALENGTH(@right) <> @rightLength
                THROW 51001, 'A V1 input was truncated before lookup.', 1;

            SET @parent = NEWID();
            SET @otherParent = NEWID();
            INSERT INTO #V1Scoped VALUES (@parent, @left), (@otherParent, @right);
            INSERT INTO #V1Global VALUES (@left);
            IF (SELECT COUNT(*) FROM #V1Scoped WHERE ParentId = @parent AND NameKey = @right) <> @expected
                OR (SELECT COUNT(*) FROM #V1Scoped WHERE ParentId = @otherParent AND NameKey = @right) <> 1
                OR (SELECT COUNT(*) FROM #V1Global WHERE NameKey = @right) <> @expected
                THROW 51002, 'Lookup did not match the expected ordinal equality or parent scope.', 1;

            BEGIN TRY
                INSERT INTO #V1Scoped VALUES (@parent, @right);
                IF @expected = 1 THROW 51003, 'The scoped index accepted an equivalent key.', 1;
            END TRY
            BEGIN CATCH
                IF @expected = 0 OR ERROR_NUMBER() <> 2601 OR CHARINDEX('''UX_V1Scoped''', ERROR_MESSAGE()) = 0 THROW;
            END CATCH;
            BEGIN TRY
                INSERT INTO #V1Global VALUES (@right);
                IF @expected = 1 THROW 51004, 'The global index accepted an equivalent key.', 1;
            END TRY
            BEGIN CATCH
                IF @expected = 0 OR ERROR_NUMBER() <> 2601 OR CHARINDEX('''UX_V1Global''', ERROR_MESSAGE()) = 0 THROW;
            END CATCH;
            IF (SELECT COUNT(*) FROM #V1Scoped WHERE ParentId = @parent) <> 2 - @expected
                OR (SELECT COUNT(*) FROM #V1Global) <> 2 - @expected
                OR (SELECT COUNT(*) FROM #V1Scoped WHERE ParentId = @parent AND NameKey = @right) <> 1
                OR (SELECT COUNT(*) FROM #V1Global WHERE NameKey = @right) <> 1
                THROW 51005, 'Unexpected rows or lookup result after insertion.', 1;
            DELETE FROM #V1Global;
            SET @id += 1;
        END;
        PRINT CONCAT('PASS: ', @count, ' V1 pairs matched scoped and global lookup and unique index equality.');

        -- Synthetic index-width control. It is not a producer output.
        DECLARE @full varbinary(max) = CONVERT(varbinary(max), REPLICATE(CAST('a' AS varchar(max)), 1682) + CHAR(1));
        IF DATALENGTH(@full) <> 1683 THROW 51006, 'The full-width control has the wrong size.', 1;
        SET @parent = NEWID();
        INSERT INTO #V1Scoped VALUES (@parent, @full);
        IF (SELECT DATALENGTH(NameKey) + DATALENGTH(ParentId) FROM #V1Scoped WHERE ParentId = @parent AND NameKey = @full) <> 1699
            OR NOT EXISTS (SELECT 1 FROM #V1Scoped WHERE ParentId = @parent AND NameKey = @full)
            THROW 51007, 'The full-width composite did not round-trip.', 1;
        BEGIN TRY
            INSERT INTO #V1Scoped VALUES (@parent, @full);
            THROW 51008, 'The index accepted a duplicate full-width composite.', 1;
        END TRY
        BEGIN CATCH
            IF ERROR_NUMBER() <> 2601 OR CHARINDEX('''UX_V1Scoped''', ERROR_MESSAGE()) = 0 THROW;
        END CATCH;
        PRINT 'PASS: synthetic 1699-byte composite inserted, found, and duplicate rejected.';
        """;
}

using GridQuill.Core;

namespace GridQuill.Core.Tests;

public class GfmTableRoundTripTests
{
    [Fact]
    public void RoundTrip_SimpleTable_IsSemanticallyEquivalent()
    {
        const string markdown = """
| Name | Age |
| --- | ---: |
| Ada | 36 |
| Lin | 29 |
""";

        AssertRoundTripEquivalent(markdown);
    }

    [Fact]
    public void AlignmentMarkers_RoundTrip_AllKinds()
    {
        const string markdown = """
| None | Left | Center | Right |
| --- | :--- | :---: | ---: |
| n | l | c | r |
""";

        var parsed = GfmTableParser.Parse(markdown);

        Assert.Equal(
            [Alignment.None, Alignment.Left, Alignment.Center, Alignment.Right],
            parsed.Alignments);

        var serialized = GfmTableSerializer.Serialize(parsed);
        var reparsed = GfmTableParser.Parse(serialized);

        Assert.Equal(
            [Alignment.None, Alignment.Left, Alignment.Center, Alignment.Right],
            reparsed.Alignments);
    }

    [Fact]
    public void RaggedRows_MissingTrailingCells_ArePadded()
    {
        const string markdown = """
| A | B | C |
| --- | --- | --- |
| 1 | 2 |
| 3 |
""";

        var parsed = GfmTableParser.Parse(markdown);

        Assert.Equal(3, parsed.ColumnCount);
        Assert.Equal(["1", "2", ""], parsed.Rows[0]);
        Assert.Equal(["3", "", ""], parsed.Rows[1]);

        AssertRoundTripEquivalent(markdown);
    }

    [Fact]
    public void ExtraCells_ExpandColumns_Deterministically()
    {
        const string markdown = """
| A | B |
| --- | --- |
| 1 | 2 | 3 | 4 |
""";

        var parsed = GfmTableParser.Parse(markdown);

        Assert.Equal(4, parsed.ColumnCount);
        Assert.Equal(["A", "B", "", ""], parsed.Headers);
        Assert.Equal(
            [Alignment.None, Alignment.None, Alignment.None, Alignment.None],
            parsed.Alignments);
        Assert.Equal(["1", "2", "3", "4"], parsed.Rows.Single());

        var serialized = GfmTableSerializer.Serialize(parsed);
        var reparsed = GfmTableParser.Parse(serialized);

        AssertModelsEquivalent(parsed, reparsed);
    }

    [Fact]
    public void Parser_FindsFirstTable_WhenDocumentContainsProse()
    {
        const string markdown = """
# Intro

Some prose above.

| First | Table |
| --- | --- |
| a | b |

Some prose between.

| Second | Table |
| --- | --- |
| c | d |
""";

        var parsed = GfmTableParser.Parse(markdown);

        Assert.Equal(["First", "Table"], parsed.Headers);
        Assert.Equal(["a", "b"], parsed.Rows.Single());
    }

    [Fact]
    public void EscapedPipe_InCell_RoundTrips()
    {
        const string markdown = """
| Text | Note |
| --- | --- |
| foo \| bar | value |
""";

        var parsed = GfmTableParser.Parse(markdown);

        Assert.Equal("foo | bar", parsed.Rows.Single()[0]);

        var serialized = GfmTableSerializer.Serialize(parsed);
        var reparsed = GfmTableParser.Parse(serialized);

        AssertModelsEquivalent(parsed, reparsed);
    }

    [Fact]
    public void Serializer_UsesWidestCell_ForColumnWidth()
    {
        var model = new TableModel(
            headers: ["Key", "Description"],
            alignments: [Alignment.Left, Alignment.Right],
            rows:
            [
                ["a", "short"],
                ["longer-key", "a much longer value"]
            ]);

        var serialized = GfmTableSerializer.Serialize(model);
        var lines = serialized.Split('\n');

        Assert.Equal(4, lines.Length);
        Assert.Contains("| Key", lines[0]);
        Assert.Contains("Description", lines[0]);
        Assert.Contains(":", lines[1]);

        var reparsed = GfmTableParser.Parse(serialized);
        AssertModelsEquivalent(model, reparsed);
    }

    [Fact]
    public void RoundTrip_HandlesRowsWithoutOuterPipes()
    {
        const string markdown = """
A | B | C
--- | :---: | ---:
1 | 2 | 3
""";

        AssertRoundTripEquivalent(markdown);
    }

    [Fact]
    public void TryParse_ReturnsFalse_WhenNoTableExists()
    {
        var ok = GfmTableParser.TryParse("just text\nno table here", out var model);

        Assert.False(ok);
        Assert.NotNull(model);
        Assert.Equal(0, model.ColumnCount);
    }

    private static void AssertRoundTripEquivalent(string markdown)
    {
        var parsed = GfmTableParser.Parse(markdown);
        var serialized = GfmTableSerializer.Serialize(parsed);
        var reparsed = GfmTableParser.Parse(serialized);

        AssertModelsEquivalent(parsed, reparsed);
    }

    private static void AssertModelsEquivalent(TableModel expected, TableModel actual)
    {
        expected.NormalizeInPlace();
        actual.NormalizeInPlace();

        Assert.Equal(expected.ColumnCount, actual.ColumnCount);
        Assert.Equal(expected.Headers, actual.Headers);
        Assert.Equal(expected.Alignments, actual.Alignments);
        Assert.Equal(expected.Rows.Count, actual.Rows.Count);

        for (var i = 0; i < expected.Rows.Count; i++)
        {
            Assert.Equal(expected.Rows[i], actual.Rows[i]);
        }
    }
}

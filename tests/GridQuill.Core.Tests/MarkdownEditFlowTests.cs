using GridQuill.Core;

namespace GridQuill.Core.Tests;

public class MarkdownEditFlowTests
{
    [Fact]
    public void OpenEditSave_Flow_ProducesUpdatedAlignedMarkdown()
    {
        const string markdown = """
# Document Title

Intro paragraph.

| Name | Score |
| --- | ---: |
| Ada | 36 |
| Lin | 29 |

Closing paragraph.
""";

        var table = GfmTableParser.Parse(markdown);
        table.Rows[1][1] = "104";

        var savedMarkdown = GfmTableSerializer.Serialize(table);

        var reparsed = GfmTableParser.Parse(savedMarkdown);
        Assert.Equal("104", reparsed.Rows[1][1]);

        var lines = savedMarkdown.Split('\n');
        Assert.Equal("| Name | Score |", lines[0]);
        Assert.Equal("| ---  | ----: |", lines[1]);
        Assert.Equal("| Ada  | 36    |", lines[2]);
        Assert.Equal("| Lin  | 104   |", lines[3]);
    }

    [Fact]
    public void OpenEditSave_PreservesColumnAlignmentMarkers()
    {
        const string markdown = """
| Left | Center | Right |
| :--- | :----: | ----: |
| a | b | c |
""";

        var table = GfmTableParser.Parse(markdown);
        table.Rows[0][0] = "left value";
        table.Rows[0][1] = "middle";
        table.Rows[0][2] = "999";

        var savedMarkdown = GfmTableSerializer.Serialize(table);
        var reparsed = GfmTableParser.Parse(savedMarkdown);

        Assert.Equal([Alignment.Left, Alignment.Center, Alignment.Right], reparsed.Alignments);
        Assert.Equal(["left value", "middle", "999"], reparsed.Rows[0]);
    }
}

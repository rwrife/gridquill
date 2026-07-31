using GridQuill.Core;

namespace GridQuill.Core.Tests;

public class MarkdownDocumentTests
{
    [Fact]
    public void Parse_FindsAllTables_WithPreviewMetadata()
    {
        const string markdown = """
# Intro

Some prose.

| Alpha | Beta |
| --- | --- |
| 1 | 2 |

More prose.

| Name | Score |
| --- | ---: |
| Ada | 36 |
| Lin | 29 |
""";

        var document = MarkdownDocument.Parse(markdown);

        Assert.Equal(2, document.Tables.Count);

        var first = document.Tables[0];
        Assert.Equal(4, first.StartLine);
        Assert.Equal(6, first.EndLine);
        Assert.Equal(["Alpha", "Beta"], first.Table.Headers);
        Assert.Contains("Table 1", first.Preview);
        Assert.Contains("Alpha", first.Preview);

        var second = document.Tables[1];
        Assert.Equal(["Name", "Score"], second.Table.Headers);
        Assert.Equal(2, second.Table.Rows.Count);
    }

    [Fact]
    public void ReplaceTable_ChangesOnlySelectedTableLines()
    {
        const string markdown = """
# Intro

Text before.

| A | B |
| --- | --- |
| 1 | 2 |

Middle prose.

| X | Y |
| --- | --- |
| keep | same |

End.
""";

        var document = MarkdownDocument.Parse(markdown);
        var editable = document.Tables[0].CreateTableModel();
        editable.Rows[0][1] = "999";

        var saved = document.ReplaceTable(0, editable);
        var reparsed = MarkdownDocument.Parse(saved);

        Assert.Equal(2, reparsed.Tables.Count);
        Assert.Equal(["999"], [reparsed.Tables[0].Table.Rows[0][1]]);

        var originalLines = markdown.Split('\n');
        var updatedLines = saved.Split('\n');

        Assert.Equal(originalLines.Length, updatedLines.Length);

        var changedLineCount = 0;
        for (var i = 0; i < originalLines.Length; i++)
        {
            if (i < document.Tables[0].StartLine || i > document.Tables[0].EndLine)
            {
                Assert.Equal(originalLines[i], updatedLines[i]);
                continue;
            }

            if (!string.Equals(originalLines[i], updatedLines[i], StringComparison.Ordinal))
            {
                changedLineCount++;
            }
        }

        Assert.True(changedLineCount > 0);
        Assert.Equal(document.Tables[1].RawText, reparsed.Tables[1].RawText);
    }
}

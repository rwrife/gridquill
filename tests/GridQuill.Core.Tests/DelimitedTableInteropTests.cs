using GridQuill.Core;

namespace GridQuill.Core.Tests;

public class DelimitedTableInteropTests
{
    [Fact]
    public void DetectClipboardFormat_PrefersMarkdown_WhenInputIsGfmTable()
    {
        const string markdown = """
| Name | Score |
| --- | ---: |
| Ada | 42 |
""";

        var detected = DelimitedTableInterop.DetectClipboardFormat(markdown);

        Assert.Equal(ClipboardTableFormat.Markdown, detected);
    }

    [Fact]
    public void DetectClipboardFormat_DistinguishesTsvAndCsv()
    {
        const string tsv = "Name\tScore\nAda\t42\nLin\t17";
        const string csv = "Name,Score\nAda,42\nLin,17";

        Assert.Equal(ClipboardTableFormat.Tsv, DelimitedTableInterop.DetectClipboardFormat(tsv));
        Assert.Equal(ClipboardTableFormat.Csv, DelimitedTableInterop.DetectClipboardFormat(csv));
    }

    [Fact]
    public void ParseDelimited_CsvHandlesQuotedCommasAndNewlines()
    {
        const string csv = "Name,Notes,Value\r\n\"Ada\",\"line 1\nline 2, with comma\",42\r\n\"Lin\",\"\"\"quoted\"\" text\",7";

        var model = DelimitedTableInterop.ParseDelimited(csv, ',');

        Assert.Equal(["Name", "Notes", "Value"], model.Headers);
        Assert.Equal(2, model.Rows.Count);
        Assert.Equal("line 1\nline 2, with comma", model.Rows[0][1]);
        Assert.Equal("\"quoted\" text", model.Rows[1][1]);
    }

    [Fact]
    public void SerializeCsv_RoundTripsQuotedFields()
    {
        var original = new TableModel(
            headers: ["Name", "Comment", "Amount"],
            alignments: [Alignment.None, Alignment.None, Alignment.None],
            rows:
            [
                ["Ada", "comma, inside", "4.5"],
                ["Lin", "line1\nline2", "7"],
                ["Zed", "\"quoted\"", "9"]
            ]);

        var csv = DelimitedTableInterop.SerializeCsv(original);
        var reparsed = DelimitedTableInterop.ParseDelimited(csv, ',');

        Assert.Equal(original.Headers, reparsed.Headers);
        Assert.Equal(original.Rows, reparsed.Rows);
    }

    [Fact]
    public void TryParseClipboardTable_ParsesTsvFromSpreadsheetClipboard()
    {
        const string clipboard = "Item\tQty\tPrice\nWidget\t12\t4.50\nGadget\t3\t19.99";

        var ok = DelimitedTableInterop.TryParseClipboardTable(clipboard, out var model, out var format);

        Assert.True(ok);
        Assert.Equal(ClipboardTableFormat.Tsv, format);
        Assert.Equal(["Item", "Qty", "Price"], model.Headers);
        Assert.Equal(["Widget", "12", "4.50"], model.Rows[0]);
        Assert.Equal(["Gadget", "3", "19.99"], model.Rows[1]);
    }
}

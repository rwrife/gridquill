using GridQuill.Core;

namespace GridQuill.Core.Tests;

public class TableEditSessionTests
{
    [Fact]
    public void InsertDeleteRowsAndColumns_AffectSerializedMarkdown()
    {
        var session = new TableEditSession(
            new TableModel(
                headers: ["A", "B"],
                alignments: [Alignment.None, Alignment.None],
                rows:
                [
                    ["1", "2"],
                    ["3", "4"]
                ]));

        session.InsertColumn(1, "Middle");
        session.SetCell(0, 1, "m1");
        session.SetCell(1, 1, "m2");

        session.InsertRow(2);
        session.SetCell(2, 0, "5");
        session.SetCell(2, 1, "m3");
        session.SetCell(2, 2, "6");

        session.DeleteColumn(0);
        session.DeleteRow(1);

        var serialized = GfmTableSerializer.Serialize(session.Current);
        var reparsed = GfmTableParser.Parse(serialized);

        Assert.Equal(["Middle", "B"], reparsed.Headers);
        Assert.Equal(2, reparsed.Rows.Count);
        Assert.Equal(["m1", "2"], reparsed.Rows[0]);
        Assert.Equal(["m3", "6"], reparsed.Rows[1]);
    }

    [Fact]
    public void ReorderedRowsAndColumns_PersistInMarkdownOrder()
    {
        var session = new TableEditSession(
            new TableModel(
                headers: ["A", "B", "C"],
                alignments: [Alignment.None, Alignment.None, Alignment.None],
                rows:
                [
                    ["r1a", "r1b", "r1c"],
                    ["r2a", "r2b", "r2c"]
                ]));

        session.MoveColumn(2, 0);
        session.MoveRow(1, 0);

        var serialized = GfmTableSerializer.Serialize(session.Current);
        var reparsed = GfmTableParser.Parse(serialized);

        Assert.Equal(["C", "A", "B"], reparsed.Headers);
        Assert.Equal(["r2c", "r2a", "r2b"], reparsed.Rows[0]);
        Assert.Equal(["r1c", "r1a", "r1b"], reparsed.Rows[1]);
    }

    [Fact]
    public void PerColumnAlignment_EmitsExpectedDelimiterMarkers()
    {
        var session = new TableEditSession(
            new TableModel(
                headers: ["Left", "Center", "Right", "None"],
                alignments: [Alignment.None, Alignment.None, Alignment.None, Alignment.None],
                rows: [["a", "b", "c", "d"]]));

        session.SetAlignment(0, Alignment.Left);
        session.SetAlignment(1, Alignment.Center);
        session.SetAlignment(2, Alignment.Right);
        session.SetAlignment(3, Alignment.None);

        var serialized = GfmTableSerializer.Serialize(session.Current);
        var lines = serialized.Split('\n');

        Assert.Contains(":---", lines[1]);
        Assert.Contains(":---:", lines[1]);
        Assert.Contains("---:", lines[1]);

        var reparsed = GfmTableParser.Parse(serialized);
        Assert.Equal(
            [Alignment.Left, Alignment.Center, Alignment.Right, Alignment.None],
            reparsed.Alignments);
    }

    [Fact]
    public void UndoRedo_CoversCellAndStructuralEdits_WithAtLeast20Steps()
    {
        var session = new TableEditSession(
            new TableModel(
                headers: ["Only"],
                alignments: [Alignment.None],
                rows: [["0"]]),
            maxHistory: 20);

        for (var i = 1; i <= 25; i++)
        {
            session.SetCell(0, 0, i.ToString());
        }

        session.InsertColumn(1, "Second");
        session.SetCell(0, 1, "x");

        Assert.Equal(20, session.UndoCount);

        Assert.True(session.Undo());
        Assert.Equal(["Only"], session.Current.Headers);

        Assert.True(session.Redo());
        Assert.Equal(["Only", "Second"], session.Current.Headers);

        var undoSteps = 0;
        while (session.Undo())
        {
            undoSteps++;
        }

        Assert.Equal(20, undoSteps);
        Assert.Equal("7", session.Current.Rows[0][0]);

        var redoSteps = 0;
        while (session.Redo())
        {
            redoSteps++;
        }

        Assert.Equal(20, redoSteps);
        Assert.Equal("25", session.Current.Rows[0][0]);
        Assert.Equal("x", session.Current.Rows[0][1]);
    }
}

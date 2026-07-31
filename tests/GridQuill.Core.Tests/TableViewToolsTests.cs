using GridQuill.Core;

namespace GridQuill.Core.Tests;

public class TableViewToolsTests
{
    [Fact]
    public void SortView_CreatesNonDestructiveRowOrder_UntilApplied()
    {
        var model = new TableModel(
            headers: ["Name", "Score"],
            alignments: [Alignment.None, Alignment.Right],
            rows:
            [
                ["Lin", "29"],
                ["Ada", "36"],
                ["Bob", "10"]
            ]);

        var order = TableSortView.CreateRowOrder(model, columnIndex: 0, ascending: true);
        Assert.Equal([1, 2, 0], order);

        Assert.Equal("Lin", model.Rows[0][0]);
        Assert.Equal("Ada", model.Rows[1][0]);

        var sorted = TableSortView.CreateSorted(model, columnIndex: 0, ascending: true);
        Assert.Equal(["Ada", "Bob", "Lin"], sorted.Rows.Select(row => row[0]).ToArray());

        Assert.Equal(["Lin", "Ada", "Bob"], model.Rows.Select(row => row[0]).ToArray());
    }

    [Fact]
    public void FindReplace_ReplacesAcrossAllCells_InCurrentTable()
    {
        var model = new TableModel(
            headers: ["A", "B"],
            alignments: [Alignment.None, Alignment.None],
            rows:
            [
                ["foo", "bar"],
                ["Food", "baz foo"],
                ["none", "FOO"]
            ]);

        var replaced = TableFindReplace.ReplaceAllCells(
            model,
            find: "foo",
            replace: "qux",
            comparison: StringComparison.OrdinalIgnoreCase);

        Assert.Equal(4, replaced);
        Assert.Equal(["qux", "bar"], model.Rows[0]);
        Assert.Equal(["quxd", "baz qux"], model.Rows[1]);
        Assert.Equal(["none", "qux"], model.Rows[2]);
    }
}

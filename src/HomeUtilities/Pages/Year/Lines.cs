using Base.Ui;

namespace HomeUtilities.Yearly;

/// <summary>A row of a small table of the pages: the cells are text already formatted (numbers, money), the name may carry a quiet second line made of a text key with its words.</summary>
public sealed record Line(string Name, string[] Cells, string? SubKey = null, (string Name, string Value)[]? SubWords = null, bool Sum = false, string? NameKey = null, (string Name, string Value)[]? NameWords = null);

/// <summary>The tables of the year page: a name column with an optional second line and one to three columns of numbers. One shape, so the sections stay short.</summary>
public static class Lines
{
    private static void Name(ref Html h, Line r)
    {
        if (r.Sum) h.Open(Tag.Strong);
        if (r.NameKey is not null) { if (r.NameWords is { } words) h.T(r.NameKey, words); else h.T(r.NameKey); } else h.Text(r.Name);
        if (r.Sum) h.Close(Tag.Strong);
        if (r.SubKey is null) return;
        h.Open(Tag.Div); h.Class("muted"u8);
        if (r.SubWords is { } sub) h.T(r.SubKey, sub); else h.T(r.SubKey);
        h.Close(Tag.Div);
    }

    private static void Cell(ref Html h, Line r, int i)
    {
        if (r.Sum) h.Open(Tag.Strong);
        h.Text(i < r.Cells.Length ? r.Cells[i] : "");
        if (r.Sum) h.Close(Tag.Strong);
    }

    /// <summary>A table of <paramref name="rows"/> with the head words <paramref name="heads"/> (the first is the name column, then one per number column, at most three).</summary>
    public static IComponent Of(IReadOnlyList<Line> rows, params string[] heads)
    {
        var columns = new List<Column<Line>> { new(heads[0], static (ref Html h, Line r) => Name(ref h, r)) };
        if (heads.Length > 1) columns.Add(new Column<Line>(heads[1], static (ref Html h, Line r) => Cell(ref h, r, 0)) { End = true });
        if (heads.Length > 2) columns.Add(new Column<Line>(heads[2], static (ref Html h, Line r) => Cell(ref h, r, 1)) { End = true });
        if (heads.Length > 3) columns.Add(new Column<Line>(heads[3], static (ref Html h, Line r) => Cell(ref h, r, 2)) { End = true });
        return new Table<Line>(rows, [.. columns], "year.empty");
    }
}

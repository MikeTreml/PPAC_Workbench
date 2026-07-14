namespace PPACWorkbench.Core.Lookup;

/// <summary>
/// Parses the space-aligned table that <c>pac env fetch</c> prints. pac pads every column to
/// max(header, widest value), so the header line's token start offsets are valid slice points
/// for every data row - values with spaces ("System Administrator") stay intact.
/// </summary>
public static class PacFetchOutput
{
    public static IReadOnlyList<IReadOnlyDictionary<string, string>> Parse(string standardOutput)
    {
        var lines = standardOutput.Replace("\r\n", "\n").Split('\n');

        var content = lines
            .SkipWhile(line => string.IsNullOrWhiteSpace(line)
                || line.StartsWith("Connected as", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("Connected to", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (content.Length == 0 || content[0].StartsWith("No results", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var header = content[0];
        var columns = new List<(string Name, int Start)>();
        for (var i = 0; i < header.Length; i++)
        {
            if (header[i] != ' ' && (i == 0 || header[i - 1] == ' '))
            {
                var end = header.IndexOf(' ', i);
                columns.Add((header[i..(end < 0 ? header.Length : end)], i));
            }
        }

        var rows = new List<IReadOnlyDictionary<string, string>>();
        foreach (var line in content.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                break;
            }

            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < columns.Count; i++)
            {
                var start = Math.Min(columns[i].Start, line.Length);
                var end = i + 1 < columns.Count ? Math.Min(columns[i + 1].Start, line.Length) : line.Length;
                row[columns[i].Name] = line[start..end].Trim();
            }

            rows.Add(row);
        }

        return rows;
    }
}

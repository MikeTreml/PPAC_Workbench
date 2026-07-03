namespace PPACWorkbench.Core.Applications;

/// <summary>
/// Parses pasted text from the Power Platform admin center "Dynamics 365 apps" list (a 3-column form:
/// friendly name, status, publisher). Copy/paste produces many layouts - one tab/space-separated row
/// per app, three lines per app, or the status inline with the name - so this locates the status token
/// anywhere and takes the app name as the text before it (or the line above). The status and publisher
/// columns are never returned.
/// </summary>
public static class AppUpdateListParser
{
    public const string UpdateAvailable = "Update available";

    public static IReadOnlyList<string> ParseFriendlyNames(string pastedText, string statusToken = UpdateAvailable)
    {
        var names = new List<string>();
        if (string.IsNullOrWhiteSpace(pastedText))
        {
            return names;
        }

        var lines = pastedText.Split('\n')
            .Select(NormalizeLine)
            .Where(line => line.Length > 0)
            .ToArray();

        if (LooksLikeThreeLineRows(lines, statusToken))
        {
            for (var i = 0; i + 1 < lines.Length; i += 3)
            {
                if (ContainsStatus(lines[i + 1], statusToken))
                {
                    AddName(names, lines[i], statusToken);
                }
            }

            return names;
        }

        foreach (var line in lines)
        {
            var statusIndex = line.IndexOf(statusToken, StringComparison.OrdinalIgnoreCase);
            if (statusIndex < 0)
            {
                continue;
            }

            if (statusIndex > 0)
            {
                // Inline row "Name <sep> Status <sep> Publisher": the name is everything before status.
                var prefix = line[..statusIndex];
                if (HasNameCharacters(prefix))
                {
                    AddName(names, prefix, statusToken);
                }
            }
        }

        return names;
    }

    private static string NormalizeLine(string rawLine) =>
        new string(rawLine.Select(ch => char.IsWhiteSpace(ch) ? ' ' : ch).ToArray()).Trim();

    private static bool LooksLikeThreeLineRows(IReadOnlyList<string> lines, string statusToken)
    {
        if (lines.Count < 2)
        {
            return false;
        }

        var rowCount = 0;
        for (var i = 0; i + 1 < lines.Count; i += 3)
        {
            if (IsLikelyStatusLine(lines[i], statusToken))
            {
                return false;
            }

            if (!IsLikelyStatusLine(lines[i + 1], statusToken))
            {
                return false;
            }

            rowCount++;
        }

        return rowCount > 0;
    }

    private static bool ContainsStatus(string value, string statusToken) =>
        value.IndexOf(statusToken, StringComparison.OrdinalIgnoreCase) >= 0;

    private static bool IsLikelyStatusLine(string value, string statusToken) =>
        ContainsStatus(value, statusToken) ||
        value.Contains("installed", StringComparison.OrdinalIgnoreCase) ||
        value.Contains("available", StringComparison.OrdinalIgnoreCase);

    private static void AddName(List<string> names, string candidate, string statusToken)
    {
        var name = candidate.Trim();
        if (name.Length == 0 || string.Equals(name, statusToken, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            names.Add(name);
        }
    }

    private static bool HasNameCharacters(string value) => value.Any(char.IsLetterOrDigit);
}

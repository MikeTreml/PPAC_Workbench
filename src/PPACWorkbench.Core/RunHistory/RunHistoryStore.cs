using System.Text.Json;

namespace PPACWorkbench.Core.RunHistory;

public sealed class RunHistoryStore(string storagePath)
{
    public async Task AppendAsync(RunRecord record, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(storagePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var line = JsonSerializer.Serialize(record) + Environment.NewLine;
        await File.AppendAllTextAsync(storagePath, line, cancellationToken);
    }

    public async Task<IReadOnlyList<RunRecord>> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(storagePath))
        {
            return [];
        }

        var rows = new List<RunRecord>();
        foreach (var line in await File.ReadAllLinesAsync(storagePath, cancellationToken))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                var record = JsonSerializer.Deserialize<RunRecord>(line);
                if (record is not null)
                {
                    rows.Add(record);
                }
            }
            catch (JsonException)
            {
                // A torn write (e.g. app killed mid-append) must not make the whole history unreadable.
            }
        }

        return rows.OrderByDescending(row => row.StartedAt).ToArray();
    }
}

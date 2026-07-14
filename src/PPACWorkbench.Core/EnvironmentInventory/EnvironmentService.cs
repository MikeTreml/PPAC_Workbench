using System.Text.Json;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.EnvironmentInventory;

public sealed class EnvironmentService(ICommandRunner runner)
{
    public Task<IReadOnlyList<EnvironmentRecord>> ListAsync(CancellationToken cancellationToken) =>
        ListAsync(null, cancellationToken);

    public async Task<IReadOnlyList<EnvironmentRecord>> ListAsync(
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync("pac", ["admin", "list", "--json"], null, progress, cancellationToken);
        if (result.IndicatesFailure)
        {
            throw result.CreateFailureException();
        }

        return Parse(result.StandardOutput);
    }

    public static IReadOnlyList<EnvironmentRecord> Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var elements = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("value", out var value)
            ? value.EnumerateArray()
            : root.ValueKind == JsonValueKind.Array
                ? root.EnumerateArray()
                : [];

        var rows = new List<EnvironmentRecord>();
        foreach (var item in elements)
        {
            var id = ReadFirstString(item, "EnvironmentId", "EnvironmentIdentifier", "Id", "Name");
            if (string.IsNullOrWhiteSpace(id))
            {
                continue;
            }

            rows.Add(new EnvironmentRecord(
                id,
                ReadFirstString(item, "DisplayName", "FriendlyName", "Name"),
                ReadFirstString(item, "EnvironmentUrl", "Url"),
                ReadFirstString(item, "Type", "EnvironmentType"),
                ReadFirstString(item, "Region", "Location"),
                ReadFirstString(item, "OrganizationId")));
        }

        return rows
            .OrderBy(row => row.DisplayName ?? row.EnvironmentId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.EnvironmentId, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string? ReadFirstString(JsonElement item, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            if (!item.TryGetProperty(propertyName, out var value))
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }

            if (value.ValueKind == JsonValueKind.Object &&
                value.TryGetProperty("Id", out var idValue) &&
                idValue.ValueKind == JsonValueKind.String)
            {
                return idValue.GetString();
            }
        }

        return null;
    }
}

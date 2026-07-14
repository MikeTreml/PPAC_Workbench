using System.Text.Json;

namespace PPACWorkbench.Core.EnvironmentInventory;

/// <summary>A user-supplied note and owner attached to an environment, keyed by environment id.</summary>
public sealed record EnvironmentAnnotation
{
    public string Note { get; init; } = "";

    public string AssignedUser { get; init; } = "";

    /// <summary>Manually entered Finance &amp; Operations URL - no PAC/admin call reliably returns it.</summary>
    public string FinOpsUrl { get; init; } = "";

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Note)
        && string.IsNullOrWhiteSpace(AssignedUser)
        && string.IsNullOrWhiteSpace(FinOpsUrl);
}

/// <summary>
/// Persists environment annotations (note + assigned user) keyed by environment id, so they survive
/// restarts and join back onto the live inventory by id. Annotations whose id is not in the current
/// inventory are preserved on disk but simply not shown.
/// </summary>
public sealed class EnvironmentAnnotationStore(string storagePath)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static EnvironmentAnnotationStore CreateDefault()
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PPACWorkbench",
            "environment-annotations.json");
        return new EnvironmentAnnotationStore(path);
    }

    public async Task<Dictionary<string, EnvironmentAnnotation>> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(storagePath))
        {
            return new Dictionary<string, EnvironmentAnnotation>(StringComparer.OrdinalIgnoreCase);
        }

        await using var stream = File.OpenRead(storagePath);
        var loaded = await JsonSerializer.DeserializeAsync<Dictionary<string, EnvironmentAnnotation>>(
            stream, Options, cancellationToken);
        return loaded is null
            ? new Dictionary<string, EnvironmentAnnotation>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, EnvironmentAnnotation>(loaded, StringComparer.OrdinalIgnoreCase);
    }

    public async Task SaveAsync(
        IReadOnlyDictionary<string, EnvironmentAnnotation> annotations,
        CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(storagePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var stream = File.Create(storagePath);
        await JsonSerializer.SerializeAsync(stream, annotations, Options, cancellationToken);
    }
}

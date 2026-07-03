using System.Text.Json;

namespace PPACWorkbench.Core.Settings;

public sealed class SettingsStore(string storagePath)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static SettingsStore CreateDefault()
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PPACWorkbench",
            "settings.json");
        return new SettingsStore(path);
    }

    public async Task<WorkbenchSettings> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(storagePath))
        {
            return new WorkbenchSettings();
        }

        await using var stream = File.OpenRead(storagePath);
        return await JsonSerializer.DeserializeAsync<WorkbenchSettings>(stream, Options, cancellationToken)
            ?? new WorkbenchSettings();
    }

    public async Task SaveAsync(WorkbenchSettings settings, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(storagePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var stream = File.Create(storagePath);
        await JsonSerializer.SerializeAsync(stream, settings, Options, cancellationToken);
    }
}

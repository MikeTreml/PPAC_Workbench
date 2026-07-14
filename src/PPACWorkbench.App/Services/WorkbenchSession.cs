using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using PPACWorkbench.Core.EnvironmentInventory;

namespace PPACWorkbench.App.Services;

public sealed partial class WorkbenchSession : ObservableObject
{
    // Streamed pac output logs a line at a time; the cap bounds the per-line rebinding cost
    // (the TextBox binding needs the full string on every append).
    private const int MaxLogLength = 512 * 1024;

    private readonly StringBuilder logBuilder = new();

    [ObservableProperty]
    private EnvironmentRecord? selectedEnvironment;

    public string LogText => logBuilder.ToString();

    /// <summary>
    /// App-wide environment inventory. Shared by the global header picker and the Environments page
    /// so a selection made anywhere is reflected everywhere.
    /// </summary>
    public ObservableCollection<EnvironmentRecord> Environments { get; } = [];

    partial void OnSelectedEnvironmentChanged(EnvironmentRecord? value)
    {
        if (value is not null)
        {
            AppendLog($"Selected environment: {value.Label}");
        }
    }

    /// <summary>
    /// Loads the environment inventory via PAC into <see cref="Environments"/>, preserving the
    /// current selection by id when possible. Returns the number of environments loaded.
    /// </summary>
    public async Task<int> RefreshEnvironmentsAsync(EnvironmentService environmentService, CancellationToken cancellationToken)
    {
        AppendLog("> pac admin list --json");
        var rows = await environmentService.ListAsync(new Progress<string>(AppendLog), cancellationToken);

        var previousId = SelectedEnvironment?.EnvironmentId;
        Environments.Clear();
        foreach (var row in rows)
        {
            Environments.Add(row);
        }

        SelectedEnvironment = previousId is null
            ? null
            : Environments.FirstOrDefault(environment => environment.EnvironmentId == previousId);

        AppendLog($"Loaded {Environments.Count} environments");
        return Environments.Count;
    }

    public void AppendLog(string message)
    {
        var timestamp = DateTimeOffset.Now.ToString("HH:mm:ss");
        logBuilder.Append('[').Append(timestamp).Append("] ").Append(message).AppendLine();
        TrimLog();
        OnPropertyChanged(nameof(LogText));
    }

    public void AppendBlank()
    {
        logBuilder.AppendLine();
        OnPropertyChanged(nameof(LogText));
    }

    private void TrimLog()
    {
        if (logBuilder.Length <= MaxLogLength)
        {
            return;
        }

        // Drop the oldest half so trimming is amortized rather than per-append.
        logBuilder.Remove(0, logBuilder.Length - MaxLogLength / 2);
    }
}

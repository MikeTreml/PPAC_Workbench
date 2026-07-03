using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Data;

/// <summary>
/// Configuration Migration Tool style data movement (<c>pac data export/import</c>).
/// </summary>
public sealed class DataMigrationService(ICommandRunner runner)
{
    public Task<CommandResult> ExportAsync(
        string environment,
        string schemaFile,
        string? dataFile,
        bool overwrite,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "data", "export",
            "--environment", environment,
            "--schemaFile", schemaFile
        };
        if (!string.IsNullOrWhiteSpace(dataFile))
        {
            args.AddRange(["--dataFile", dataFile]);
        }

        if (overwrite)
        {
            args.Add("--overwrite");
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }

    public Task<CommandResult> ImportAsync(
        string environment,
        string dataPath,
        int? connectionCount,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "data", "import",
            "--environment", environment,
            "--data", dataPath
        };
        if (connectionCount is > 0)
        {
            args.AddRange(["--connection-count", connectionCount.Value.ToString()]);
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }
}

using System.Text.RegularExpressions;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Solutions;

public sealed record SolutionRecord(string UniqueName, string? FriendlyName, string Version, bool IsManaged);

public sealed record SolutionExportOptions(
    string Environment,
    string Name,
    string Path,
    bool Managed = false,
    bool Overwrite = true);

public sealed record SolutionImportOptions(
    string Environment,
    string Path,
    bool ActivatePlugins = false,
    bool ForceOverwrite = false,
    bool PublishChanges = false,
    bool StageAndUpgrade = false,
    bool SkipLowerVersion = false);

public sealed record SolutionCheckOptions(
    string Environment,
    string Path,
    string? OutputDirectory = null);

public sealed record SolutionPackOptions(
    string ZipFile,
    string Folder,
    string PackageType);

public sealed record SolutionComponentAddition(
    string SolutionUniqueName,
    string Component,
    string ComponentType,
    bool AddRequiredComponents = false);

/// <summary>
/// Solution lifecycle operations (<c>pac solution ...</c>): list, export/import, upgrade,
/// versioning, delete, publish-all, checker, and SolutionPackager pack/unpack.
/// </summary>
public sealed class SolutionService(ICommandRunner runner)
{
    public async Task<IReadOnlyList<SolutionRecord>> ListAsync(
        string environment, bool includeSystemSolutions, CancellationToken cancellationToken)
    {
        var args = new List<string> { "solution", "list", "--environment", environment };
        if (includeSystemSolutions)
        {
            args.Add("--includeSystemSolutions");
        }

        var result = await runner.RunPacOrThrowAsync(args, null, cancellationToken);
        return ParseList(result.StandardOutput);
    }

    /// <summary>
    /// Parses the <c>pac solution list</c> table. A data row ends in a version-like token followed
    /// by a True/False managed flag; the first token is the unique name (never contains spaces)
    /// and everything between is the friendly name. Preamble lines don't match and are skipped.
    /// </summary>
    public static IReadOnlyList<SolutionRecord> ParseList(string output)
    {
        var rows = new List<SolutionRecord>();
        if (string.IsNullOrWhiteSpace(output))
        {
            return rows;
        }

        foreach (var line in output.Split('\n'))
        {
            var tokens = line.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 3 || !bool.TryParse(tokens[^1], out var managed))
            {
                continue;
            }

            var version = tokens[^2];
            if (!Regex.IsMatch(version, @"^\d+(\.\d+)+$"))
            {
                continue;
            }

            var friendly = tokens.Length > 3 ? string.Join(' ', tokens[1..^2]) : null;
            rows.Add(new SolutionRecord(tokens[0], friendly, version, managed));
        }

        return rows;
    }

    public Task<CommandResult> ExportAsync(
        SolutionExportOptions options, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "solution", "export",
            "--environment", options.Environment,
            "--name", options.Name,
            "--path", options.Path
        };
        if (options.Managed)
        {
            args.Add("--managed");
        }

        if (options.Overwrite)
        {
            args.Add("--overwrite");
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }

    public Task<CommandResult> ImportAsync(
        SolutionImportOptions options, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "solution", "import",
            "--environment", options.Environment,
            "--path", options.Path
        };
        if (options.ActivatePlugins)
        {
            args.Add("--activate-plugins");
        }

        if (options.ForceOverwrite)
        {
            args.Add("--force-overwrite");
        }

        if (options.PublishChanges)
        {
            args.Add("--publish-changes");
        }

        if (options.StageAndUpgrade)
        {
            args.Add("--stage-and-upgrade");
        }

        if (options.SkipLowerVersion)
        {
            args.Add("--skip-lower-version");
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }

    public Task<CommandResult> UpgradeAsync(
        string environment, string solutionName, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            ["solution", "upgrade", "--environment", environment, "--solution-name", solutionName],
            progress,
            cancellationToken);

    public Task<CommandResult> GetOnlineVersionAsync(
        string environment, string solutionName, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            ["solution", "online-version", "--environment", environment, "--solution-name", solutionName],
            progress,
            cancellationToken);

    public Task<CommandResult> SetOnlineVersionAsync(
        string environment, string solutionName, string version, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            [
                "solution", "online-version",
                "--environment", environment,
                "--solution-name", solutionName,
                "--solution-version", version
            ],
            progress,
            cancellationToken);

    public Task<CommandResult> DeleteAsync(
        string environment, string solutionName, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            ["solution", "delete", "--environment", environment, "--solution-name", solutionName],
            progress,
            cancellationToken);

    public Task<CommandResult> PublishAllAsync(
        string environment, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            ["solution", "publish", "--environment", environment], progress, cancellationToken);

    public Task<CommandResult> CheckAsync(
        SolutionCheckOptions options, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "solution", "check",
            "--environment", options.Environment,
            "--path", options.Path
        };
        if (!string.IsNullOrWhiteSpace(options.OutputDirectory))
        {
            args.AddRange(["--outputDirectory", options.OutputDirectory]);
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }

    public Task<CommandResult> PackAsync(
        SolutionPackOptions options, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            ["solution", "pack", "--zipfile", options.ZipFile, "--folder", options.Folder, "--packagetype", options.PackageType],
            progress,
            cancellationToken);

    public Task<CommandResult> UnpackAsync(
        SolutionPackOptions options, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            ["solution", "unpack", "--zipfile", options.ZipFile, "--folder", options.Folder, "--packagetype", options.PackageType],
            progress,
            cancellationToken);

    public Task<CommandResult> AddComponentAsync(
        string environment, SolutionComponentAddition addition, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "solution", "add-solution-component",
            "--environment", environment,
            "--solutionUniqueName", addition.SolutionUniqueName,
            "--component", addition.Component,
            "--componentType", addition.ComponentType
        };
        if (addition.AddRequiredComponents)
        {
            args.Add("--AddRequiredComponents");
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }
}

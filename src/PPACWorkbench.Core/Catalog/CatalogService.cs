using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Catalog;

public sealed record CatalogInstallOptions(
    string Environment,
    string CatalogItemId,
    string? TargetEnvironment = null,
    string? TargetVersion = null,
    bool PollStatus = false);

public sealed record CatalogSubmitOptions(
    string Environment,
    string Path,
    string? PackageZip = null,
    string? SolutionZip = null,
    bool PollStatus = false);

/// <summary>
/// Power Platform catalog operations (<c>pac catalog ...</c>): list, install, submit, and
/// request status.
/// </summary>
public sealed class CatalogService(ICommandRunner runner)
{
    public Task<CommandResult> ListAsync(
        string environment, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(["catalog", "list", "--environment", environment], progress, cancellationToken);

    public Task<CommandResult> StatusAsync(
        string environment, string trackingId, string requestType,
        IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            ["catalog", "status", "--environment", environment, "--tracking-id", trackingId, "--type", requestType],
            progress,
            cancellationToken);

    public Task<CommandResult> InstallAsync(
        CatalogInstallOptions options, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "catalog", "install",
            "--environment", options.Environment,
            "--catalog-item-id", options.CatalogItemId
        };
        if (!string.IsNullOrWhiteSpace(options.TargetEnvironment))
        {
            args.AddRange(["--target-env", options.TargetEnvironment]);
        }

        if (!string.IsNullOrWhiteSpace(options.TargetVersion))
        {
            args.AddRange(["--target-version", options.TargetVersion]);
        }

        if (options.PollStatus)
        {
            args.Add("--poll-status");
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }

    public Task<CommandResult> SubmitAsync(
        CatalogSubmitOptions options, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "catalog", "submit",
            "--environment", options.Environment,
            "--path", options.Path
        };
        if (!string.IsNullOrWhiteSpace(options.PackageZip))
        {
            args.AddRange(["--package-zip", options.PackageZip]);
        }

        if (!string.IsNullOrWhiteSpace(options.SolutionZip))
        {
            args.AddRange(["--solution-zip", options.SolutionZip]);
        }

        if (options.PollStatus)
        {
            args.Add("--poll-status");
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }
}

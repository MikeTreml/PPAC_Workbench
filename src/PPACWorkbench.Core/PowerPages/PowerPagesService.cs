using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.PowerPages;

public sealed record PagesDownloadOptions(
    string Environment,
    string Path,
    string WebSiteId,
    bool Overwrite = false,
    string? ModelVersion = null);

public sealed record PagesUploadOptions(
    string Environment,
    string Path,
    string? DeploymentProfile = null,
    bool ForceUploadAll = false,
    string? ModelVersion = null);

public sealed record CodeSiteUploadOptions(
    string RootPath,
    string? CompiledPath = null,
    string? SiteName = null);

/// <summary>
/// Power Pages website and code-site content movement (<c>pac pages ...</c>).
/// </summary>
public sealed class PowerPagesService(ICommandRunner runner)
{
    public Task<CommandResult> ListAsync(
        string environment, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(["pages", "list", "--environment", environment], progress, cancellationToken);

    public Task<CommandResult> DownloadAsync(
        PagesDownloadOptions options, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "pages", "download",
            "--environment", options.Environment,
            "--path", options.Path,
            "--webSiteId", options.WebSiteId
        };
        if (options.Overwrite)
        {
            args.Add("--overwrite");
        }

        if (!string.IsNullOrWhiteSpace(options.ModelVersion))
        {
            args.AddRange(["--modelVersion", options.ModelVersion]);
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }

    public Task<CommandResult> UploadAsync(
        PagesUploadOptions options, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "pages", "upload",
            "--environment", options.Environment,
            "--path", options.Path
        };
        if (!string.IsNullOrWhiteSpace(options.DeploymentProfile))
        {
            args.AddRange(["--deploymentProfile", options.DeploymentProfile]);
        }

        if (options.ForceUploadAll)
        {
            args.Add("--forceUploadAll");
        }

        if (!string.IsNullOrWhiteSpace(options.ModelVersion))
        {
            args.AddRange(["--modelVersion", options.ModelVersion]);
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }

    public Task<CommandResult> DownloadCodeSiteAsync(
        string environment, string path, string webSiteId, bool overwrite,
        IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "pages", "download-code-site",
            "--environment", environment,
            "--path", path,
            "--webSiteId", webSiteId
        };
        if (overwrite)
        {
            args.Add("--overwrite");
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }

    public Task<CommandResult> UploadCodeSiteAsync(
        CodeSiteUploadOptions options, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string> { "pages", "upload-code-site", "--rootPath", options.RootPath };
        if (!string.IsNullOrWhiteSpace(options.CompiledPath))
        {
            args.AddRange(["--compiledPath", options.CompiledPath]);
        }

        if (!string.IsNullOrWhiteSpace(options.SiteName))
        {
            args.AddRange(["--siteName", options.SiteName]);
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }
}

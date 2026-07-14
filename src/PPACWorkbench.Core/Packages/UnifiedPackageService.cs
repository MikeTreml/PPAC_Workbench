using System.IO.Compression;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Packages;

public sealed class UnifiedPackageService(ICommandRunner runner)
{
    public async Task<IReadOnlyList<CommandResult>> ConvertAndDeployAsync(
        PackageDeployOptions options,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(options.DeployableZipPath))
        {
            throw new FileNotFoundException("Deployable runtime ZIP was not found.", options.DeployableZipPath);
        }

        if (!File.Exists(options.ModelUtilPath))
        {
            throw new FileNotFoundException("ModelUtil.exe was not found.", options.ModelUtilPath);
        }

        Directory.CreateDirectory(options.UnifiedOutputPath);

        var convert = await runner.RunAsync(
            options.ModelUtilPath,
            ["-convertToUnifiedPackage", $"-file={options.DeployableZipPath}", $"-outputpath={options.UnifiedOutputPath}"],
            null,
            progress,
            cancellationToken);

        if (!convert.Succeeded)
        {
            throw convert.CreateFailureException();
        }

        var templatePackage = Path.Combine(options.UnifiedOutputPath, "TemplatePackage.dll");
        if (!File.Exists(templatePackage))
        {
            throw new FileNotFoundException("TemplatePackage.dll was not produced by ModelUtil.", templatePackage);
        }

        var deploy = await DeployPackageAsync(templatePackage, options.EnvironmentUrlOrId, progress, cancellationToken);

        if (options.CleanOutputAfterSuccess)
        {
            CleanDirectoryContents(options.UnifiedOutputPath);
        }

        return [convert, deploy];
    }

    public async Task<CommandResult> DeployPackageAsync(
        string packageDllPath,
        string environmentUrlOrId,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(packageDllPath))
        {
            throw new FileNotFoundException("Unified package DLL was not found.", packageDllPath);
        }

        var deploy = await runner.RunAsync(
            "pac",
            ["package", "deploy", "--logConsole", "--environment", environmentUrlOrId, "--package", packageDllPath],
            null,
            progress,
            cancellationToken);

        if (!deploy.Succeeded)
        {
            throw deploy.CreateFailureException();
        }

        return deploy;
    }

    /// <summary>
    /// Deploys a unified package from a build-artifact ZIP (e.g. the PPACDeployablePackage artifact
    /// from Azure DevOps): extracts to a temp folder so TemplatePackage.dll keeps the sibling
    /// content files the Package Deployer requires, then deploys. The extracted copy is removed on
    /// success and kept for inspection on failure.
    /// </summary>
    public async Task<CommandResult> DeployPackageArchiveAsync(
        string archivePath,
        string environmentUrlOrId,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(archivePath))
        {
            throw new FileNotFoundException("Package artifact ZIP was not found.", archivePath);
        }

        var extractPath = Path.Combine(Path.GetTempPath(), "PPACWorkbench", $"artifact-{Guid.NewGuid():N}");
        Directory.CreateDirectory(extractPath);
        progress?.Report($"Extracting {archivePath} to {extractPath}");
        await Task.Run(() => ZipFile.ExtractToDirectory(archivePath, extractPath), cancellationToken);

        var templatePackage = Directory
            .EnumerateFiles(extractPath, "TemplatePackage.dll", SearchOption.AllDirectories)
            .FirstOrDefault()
            ?? throw new InvalidOperationException(
                "TemplatePackage.dll was not found inside the ZIP. Download the entire unified package artifact (e.g. PPACDeployablePackage), not individual files.");

        var deploy = await DeployPackageAsync(templatePackage, environmentUrlOrId, progress, cancellationToken);
        Directory.Delete(extractPath, recursive: true);
        return deploy;
    }

    private static void CleanDirectoryContents(string path)
    {
        var root = Path.GetFullPath(path);
        foreach (var entry in Directory.EnumerateFileSystemEntries(root))
        {
            var fullPath = Path.GetFullPath(entry);
            if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Refusing to clean outside {root}.");
            }

            if (Directory.Exists(fullPath))
            {
                Directory.Delete(fullPath, recursive: true);
            }
            else
            {
                File.Delete(fullPath);
            }
        }
    }
}

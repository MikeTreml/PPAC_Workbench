using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Packages;

public sealed class UnifiedPackageService(ICommandRunner runner)
{
    public async Task<IReadOnlyList<CommandResult>> ConvertAndDeployAsync(
        PackageDeployOptions options,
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

        var deploy = await runner.RunAsync(
            "pac",
            ["package", "deploy", "--logConsole", "--environment", options.EnvironmentUrlOrId, "--package", templatePackage],
            null,
            cancellationToken);

        if (!deploy.Succeeded)
        {
            throw deploy.CreateFailureException();
        }

        if (options.CleanOutputAfterSuccess)
        {
            CleanDirectoryContents(options.UnifiedOutputPath);
        }

        return [convert, deploy];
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

using System.Security;
using System.Xml.Linq;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.FinOps;

/// <summary>
/// Pushes D365 F&amp;O update NuGet packages (compiler tools, platform/application BuildXpp refs)
/// to an Azure DevOps artifacts feed and updates the pipeline's packages.config to the new
/// versions. Authentication uses a temp nuget.config with PAT credentials so the push runs
/// non-interactively; the file is deleted when the push finishes.
/// </summary>
public sealed class NuGetFeedService(ICommandRunner runner)
{
    public static IReadOnlyList<NuGetPackageFile> ScanFolder(string folder)
    {
        if (!Directory.Exists(folder))
        {
            throw new DirectoryNotFoundException($"NuGet folder was not found: {folder}");
        }

        return Directory.EnumerateFiles(folder, "*.nupkg", SearchOption.TopDirectoryOnly)
            .Select(ParsePackageFileName)
            .OrderBy(package => package.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Splits "My.Package.Id.1.2.3.4.nupkg" at the first all-numeric segment.</summary>
    public static NuGetPackageFile ParsePackageFileName(string filePath)
    {
        var name = Path.GetFileNameWithoutExtension(filePath);
        var segments = name.Split('.');
        for (var i = 1; i < segments.Length; i++)
        {
            if (segments[i].Length > 0 && segments[i].All(char.IsAsciiDigit))
            {
                return new NuGetPackageFile(
                    filePath,
                    string.Join('.', segments[..i]),
                    string.Join('.', segments[i..]));
            }
        }

        return new NuGetPackageFile(filePath, name, "");
    }

    public async Task PushPackagesAsync(
        IReadOnlyList<NuGetPackageFile> packages,
        string feedUrl,
        string personalAccessToken,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var configDir = Path.Combine(Path.GetTempPath(), "PPACWorkbench", $"nuget-{Guid.NewGuid():N}");
        Directory.CreateDirectory(configDir);
        await File.WriteAllTextAsync(
            Path.Combine(configDir, "nuget.config"),
            BuildConfigXml(feedUrl, personalAccessToken),
            cancellationToken);

        try
        {
            foreach (var package in packages)
            {
                progress?.Report($"Pushing {package.FileName}");
                var result = await runner.RunAsync(
                    "dotnet",
                    ["nuget", "push", package.FilePath, "--source", "WorkbenchPushFeed", "--api-key", "az", "--skip-duplicate"],
                    configDir,
                    progress,
                    cancellationToken);

                if (result.IndicatesFailure)
                {
                    throw result.CreateFailureException();
                }
            }
        }
        finally
        {
            Directory.Delete(configDir, recursive: true);
        }
    }

    /// <summary>Rewrites matching &lt;package&gt; versions in a pipeline packages.config; returns how many changed.</summary>
    public static int UpdatePackagesConfig(string packagesConfigPath, IReadOnlyList<NuGetPackageFile> packages)
    {
        if (!File.Exists(packagesConfigPath))
        {
            throw new FileNotFoundException("packages.config was not found.", packagesConfigPath);
        }

        var versionsById = packages
            .Where(package => package.Version.Length > 0)
            .ToDictionary(package => package.Id, package => package.Version, StringComparer.OrdinalIgnoreCase);

        var document = XDocument.Load(packagesConfigPath);
        var updated = 0;
        foreach (var element in document.Descendants("package"))
        {
            var id = element.Attribute("id")?.Value;
            var version = element.Attribute("version");
            if (id is not null && version is not null
                && versionsById.TryGetValue(id, out var newVersion)
                && version.Value != newVersion)
            {
                version.Value = newVersion;
                updated++;
            }
        }

        if (updated > 0)
        {
            document.Save(packagesConfigPath);
        }

        return updated;
    }

    private static string BuildConfigXml(string feedUrl, string personalAccessToken) =>
        $"""
        <?xml version="1.0" encoding="utf-8"?>
        <configuration>
          <packageSources>
            <clear />
            <add key="WorkbenchPushFeed" value="{SecurityElement.Escape(feedUrl)}" />
          </packageSources>
          <packageSourceCredentials>
            <WorkbenchPushFeed>
              <add key="Username" value="pat" />
              <add key="ClearTextPassword" value="{SecurityElement.Escape(personalAccessToken)}" />
            </WorkbenchPushFeed>
          </packageSourceCredentials>
        </configuration>
        """;
}

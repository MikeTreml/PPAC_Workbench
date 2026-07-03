using System.Text.Json;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Applications;

public sealed class ApplicationService(ICommandRunner runner)
{
    public async Task<IReadOnlyList<ApplicationPackage>> ListAsync(
        string environmentId,
        string installState,
        CancellationToken cancellationToken)
    {
        var outputPath = Path.Combine(
            Path.GetTempPath(),
            $"ppac_apps_{SanitizeFileName(environmentId)}_{installState}_{Guid.NewGuid():N}.json");

        try
        {
            return await ListAsync(environmentId, installState, outputPath, cancellationToken);
        }
        finally
        {
            try
            {
                File.Delete(outputPath);
            }
            catch (IOException)
            {
                // Leaked temp file is preferable to masking the real result/exception.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    public async Task<IReadOnlyList<ApplicationPackage>> ListAsync(
        string environmentId,
        string installState,
        string outputPath,
        CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync(
            "pac",
            ["application", "list", "--environment", environmentId, "--installState", installState, "--output", outputPath],
            null,
            cancellationToken);

        if (result.IndicatesFailure)
        {
            throw result.CreateFailureException();
        }

        if (!File.Exists(outputPath))
        {
            throw new FileNotFoundException("PAC application list did not create the expected output file.", outputPath);
        }

        var json = await File.ReadAllTextAsync(outputPath, cancellationToken);
        return Parse(json, installState);
    }

    /// <summary>
    /// pac's 'All' listing doesn't return a reliable per-app install state, so 'All' is produced as
    /// the union of the two real calls, each app tagged by the call it came from. Apps present in
    /// both lists count as Installed.
    /// </summary>
    public async Task<IReadOnlyList<ApplicationPackage>> ListAllAsync(
        string environmentId,
        CancellationToken cancellationToken,
        IProgress<string>? progress = null)
    {
        progress?.Report($"> pac application list --environment {environmentId} --installState Installed");
        var installed = await ListAsync(environmentId, "Installed", cancellationToken);

        progress?.Report($"> pac application list --environment {environmentId} --installState NotInstalled");
        var notInstalled = await ListAsync(environmentId, "NotInstalled", cancellationToken);

        return installed.Select(app => app with { InstallState = "Installed" })
            .Concat(notInstalled.Select(app => app with { InstallState = "NotInstalled" }))
            .GroupBy(app => app.UniqueName, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(app => app.FriendlyName ?? app.UniqueName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<IReadOnlyList<CommandResult>> InstallOrUpdateAsync(
        ApplicationInstallPlan plan,
        CancellationToken cancellationToken,
        IProgress<string>? progress = null)
    {
        var results = new List<CommandResult>();
        var total = plan.Packages.Count;
        var index = 0;

        foreach (var package in plan.Packages)
        {
            index++;
            progress?.Report($"[{index}/{total}] Starting: {package.Label} ({package.UniqueName})");

            // Stream pac's progress output live so a long install/update isn't a silent wait.
            var result = await runner.RunAsync(
                "pac",
                ["application", "install", "--environment", plan.EnvironmentId, "--application-name", package.UniqueName],
                null,
                progress,
                cancellationToken);

            results.Add(result);

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Application {package.UniqueName} failed after {index - 1} of {total} completed: {result.FailureMessage}");
            }

            progress?.Report($"[{index}/{total}] Completed: {package.Label}");
        }

        return results;
    }

    public static IReadOnlyList<ApplicationPackage> Parse(string json, string fallbackInstallState)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var appElements = GetApplicationElements(root);

        return appElements.Select(item => new ApplicationPackage(
                ReadFirstString(item, "UniqueName", "Name", "Id", "ApplicationName") ?? string.Empty,
                ReadFirstString(item, "FriendlyName", "DisplayName", "Title"),
                ReadFirstString(item, "Publisher", "PublisherName"),
                ReadFirstString(item, "Version"),
                ReadFirstString(item, "InstallState", "State", "Status") ?? fallbackInstallState))
            .Where(app => !string.IsNullOrWhiteSpace(app.UniqueName))
            .OrderBy(app => app.FriendlyName ?? app.UniqueName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static IEnumerable<JsonElement> GetApplicationElements(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("applications", out var applications) &&
                applications.ValueKind == JsonValueKind.Array)
            {
                return applications.EnumerateArray();
            }

            if (root.TryGetProperty("Applications", out var upperApplications) &&
                upperApplications.ValueKind == JsonValueKind.Array)
            {
                return upperApplications.EnumerateArray();
            }

            if (root.TryGetProperty("value", out var value) &&
                value.ValueKind == JsonValueKind.Array)
            {
                return value.EnumerateArray();
            }
        }

        return root.ValueKind == JsonValueKind.Array ? root.EnumerateArray() : [];
    }

    private static string? ReadFirstString(JsonElement item, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            if (item.TryGetProperty(propertyName, out var value))
            {
                if (value.ValueKind == JsonValueKind.String)
                {
                    return value.GetString();
                }

                if (value.ValueKind == JsonValueKind.Number)
                {
                    return value.ToString();
                }
            }
        }

        return null;
    }

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(value.Select(ch => invalid.Contains(ch) ? '_' : ch));
    }
}

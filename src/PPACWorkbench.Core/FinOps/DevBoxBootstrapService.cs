using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.FinOps;

/// <summary>
/// Drives the bundled Bootstrap-UnifiedDev kit (F&amp;O unified dev box setup). The full
/// bootstrap and reset must run elevated in their own console, so output cannot be redirected
/// across the UAC boundary - instead the kit's structured log in its configured log directory
/// is tailed live. Verify mode needs no elevation and streams directly.
/// </summary>
public sealed class DevBoxBootstrapService(ICommandRunner runner)
{
    private const string ScriptName = "Bootstrap-UnifiedDev.ps1";
    private const string LogFilePrefix = "UnifiedDevBootstrap-";

    /// <summary>The copy of the kit bundled with the app.</summary>
    public static string DefaultScriptFolder => Path.Combine(AppContext.BaseDirectory, "Bootstrap-UnifiedDev");

    public static IReadOnlyList<string> BuildArguments(DevBoxBootstrapOptions options)
    {
        var arguments = new List<string>
        {
            "-EnvironmentMode", options.CreateNewEnvironment ? "CreateNew" : "Existing",
            "-VSEdition", options.VisualStudioEdition,
            "-AuthMethod", options.AuthMethod,
            "-InstallDGML", options.InstallDgml ? "Yes" : "No",
            "-InstallSevenZip", options.InstallSevenZip ? "Yes" : "No",
        };

        if (options.CreateNewEnvironment)
        {
            arguments.AddRange(["-PPTemplate", options.TemplateId ?? "D365_FinOps_Finance"]);
            if (!string.IsNullOrWhiteSpace(options.DisplayName))
            {
                arguments.AddRange(["-PPDisplayName", options.DisplayName]);
            }

            arguments.AddRange(["-PPLocation", options.Location ?? "unitedstates"]);
            if (!string.IsNullOrWhiteSpace(options.Region))
            {
                arguments.AddRange(["-PPRegion", options.Region]);
            }

            arguments.AddRange(["-PPDemoData", options.DemoData ? "Yes" : "No"]);
            arguments.AddRange(["-PPTimeoutMinutes", options.TimeoutMinutes.ToString()]);
        }
        else if (!string.IsNullOrWhiteSpace(options.DataverseUrl))
        {
            arguments.AddRange(["-DataverseUrl", options.DataverseUrl]);
        }

        return arguments;
    }

    /// <summary>
    /// Launches the script elevated (one UAC prompt) and tails its structured log into
    /// <paramref name="progress"/> until the process exits. Returns the exit code.
    /// </summary>
    public async Task<int> LaunchElevatedAsync(
        string scriptFolder,
        IReadOnlyList<string> scriptArguments,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var scriptPath = Path.Combine(scriptFolder, ScriptName);
        if (!File.Exists(scriptPath))
        {
            throw new FileNotFoundException("Bootstrap-UnifiedDev.ps1 was not found.", scriptPath);
        }

        var logDir = ResolveLogDirectory(scriptFolder);
        var startedAt = DateTime.Now;
        var arguments = string.Join(" ",
            new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", scriptPath }
                .Concat(scriptArguments)
                .Select(QuoteIfNeeded));

        Process process;
        try
        {
            process = Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = arguments,
                UseShellExecute = true,
                Verb = "runas",
            }) ?? throw new InvalidOperationException("The bootstrap process could not be started.");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new InvalidOperationException("Launch was cancelled at the elevation (UAC) prompt.");
        }

        progress?.Report($"Bootstrap launched elevated (PID {process.Id}); tailing {logDir}\\{LogFilePrefix}*.log");
        using (process)
        {
            await TailLogUntilExitAsync(logDir, startedAt, process, progress, cancellationToken);
            return process.ExitCode;
        }
    }

    /// <summary>Runs the kit's health checks without elevation, streaming output directly.</summary>
    public async Task<CommandResult> VerifyAsync(
        string scriptFolder,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var scriptPath = Path.Combine(scriptFolder, ScriptName);
        if (!File.Exists(scriptPath))
        {
            throw new FileNotFoundException("Bootstrap-UnifiedDev.ps1 was not found.", scriptPath);
        }

        return await runner.RunAsync(
            "powershell.exe",
            ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", scriptPath, "-Verify"],
            scriptFolder,
            progress,
            cancellationToken);
    }

    /// <summary>Newest structured log written at/after <paramref name="since"/>, or null.</summary>
    public static string? FindLatestLog(string logDirectory, DateTime since)
    {
        if (!Directory.Exists(logDirectory))
        {
            return null;
        }

        return Directory.EnumerateFiles(logDirectory, $"{LogFilePrefix}*.log")
            .Select(path => new FileInfo(path))
            .Where(file => file.LastWriteTime >= since)
            .OrderByDescending(file => file.LastWriteTime)
            .FirstOrDefault()?.FullName;
    }

    /// <summary>The kit's configured log directory (config\defaults.json paths.logDir), defaulting to C:\Temp.</summary>
    public static string ResolveLogDirectory(string scriptFolder)
    {
        var configPath = Path.Combine(scriptFolder, "config", "defaults.json");
        if (File.Exists(configPath))
        {
            using var config = JsonDocument.Parse(File.ReadAllText(configPath));
            if (config.RootElement.TryGetProperty("paths", out var paths)
                && paths.TryGetProperty("logDir", out var logDir)
                && logDir.GetString() is { Length: > 0 } value)
            {
                return Environment.ExpandEnvironmentVariables(value);
            }
        }

        return @"C:\Temp";
    }

    private static async Task TailLogUntilExitAsync(
        string logDirectory,
        DateTime startedAt,
        Process process,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        string? logPath = null;
        var position = 0L;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logPath ??= FindLatestLog(logDirectory, startedAt);
            if (logPath is not null)
            {
                position = await ReportNewLinesAsync(logPath, position, progress, cancellationToken);
            }

            if (process.HasExited)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }
    }

    private static async Task<long> ReportNewLinesAsync(
        string logPath,
        long position,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Seek(position, SeekOrigin.Begin);
        using var reader = new StreamReader(stream, leaveOpen: true);
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.Length > 0)
            {
                progress?.Report(line);
            }
        }

        return stream.Position;
    }

    private static string QuoteIfNeeded(string value) =>
        value.Length > 0 && !value.Any(char.IsWhiteSpace) ? value : $"\"{value}\"";
}

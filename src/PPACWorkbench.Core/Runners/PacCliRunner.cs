using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace PPACWorkbench.Core.Runners;

public sealed class PacCliRunner : ICommandRunner
{
    // Resolving the pac executable is deliberately PATH-independent where possible: a process launched
    // from a shell with a stale environment may not have the PowerAppsCLI directory on PATH, and
    // CreateProcess (UseShellExecute=false) cannot resolve the MSI's pac.cmd by bare name anyway.
    private static readonly Lazy<string?> ResolvedPac = new(ResolvePacExecutable);

    public Task<CommandResult> RunPacAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default) =>
        RunAsync("pac", arguments, null, cancellationToken);

    public Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        CancellationToken cancellationToken) =>
        RunAsync(fileName, arguments, workingDirectory, null, cancellationToken);

    public async Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        IProgress<string>? streamedOutput,
        CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var output = new StringBuilder();
        var error = new StringBuilder();
        var (launchFile, launchArgs) = ResolveInvocation(fileName, arguments);

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = launchFile,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = workingDirectory ?? Environment.CurrentDirectory
            },
            EnableRaisingEvents = true
        };

        foreach (var argument in launchArgs)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                output.AppendLine(e.Data);
                streamedOutput?.Report(e.Data);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                error.AppendLine(e.Data);
                streamedOutput?.Report(e.Data);
            }
        };

        try
        {
            process.Start();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 2)
        {
            return new CommandResult(
                fileName,
                arguments,
                -1,
                "",
                BuildNotFoundMessage(fileName, workingDirectory, ex),
                started,
                DateTimeOffset.UtcNow);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await WaitForExitOrKillAsync(process, cancellationToken);

        // WaitForExitAsync can complete before the async output handlers have drained the last
        // buffered lines; the parameterless WaitForExit flushes them.
        process.WaitForExit();

        return new CommandResult(
            fileName,
            arguments,
            process.ExitCode,
            output.ToString(),
            error.ToString(),
            started,
            DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Runs pac interactively in its own window (no output redirection) so commands such as
    /// <c>pac auth create</c> can drive the browser / device-code sign-in flow. Output is not
    /// captured; only the exit code is returned.
    /// </summary>
    public async Task<CommandResult> RunInteractiveAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var (launchFile, launchArgs) = ResolveInvocation("pac", arguments);

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = launchFile,
                UseShellExecute = true,
                CreateNoWindow = false
            },
            EnableRaisingEvents = true
        };

        foreach (var argument in launchArgs)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        try
        {
            process.Start();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 2)
        {
            return new CommandResult(
                "pac",
                arguments,
                -1,
                "",
                BuildNotFoundMessage("pac", null, ex),
                started,
                DateTimeOffset.UtcNow);
        }

        await WaitForExitOrKillAsync(process, cancellationToken);

        return new CommandResult(
            "pac",
            arguments,
            process.ExitCode,
            "",
            "",
            started,
            DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Waits for exit, killing the whole child process tree if the wait is cancelled so a
    /// cancelled install/deploy doesn't leave pac running unobserved in the background.
    /// </summary>
    private static async Task WaitForExitOrKillAsync(Process process, CancellationToken cancellationToken)
    {
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Already exited.
            }
            catch (Win32Exception)
            {
                // Access denied or already terminating; nothing more we can do.
            }

            throw;
        }
    }

    private static (string FileName, IReadOnlyList<string> Arguments) ResolveInvocation(
        string fileName,
        IReadOnlyList<string> arguments)
    {
        if (!string.Equals(fileName, "pac", StringComparison.OrdinalIgnoreCase))
        {
            return (fileName, arguments);
        }

        if (ResolvedPac.Value is { } pac)
        {
            return (pac, arguments);
        }

        // Last resort: let cmd.exe resolve pac.cmd via PATH + PATHEXT.
        var wrapped = new List<string>(arguments.Count + 2) { "/c", "pac" };
        wrapped.AddRange(arguments);
        return ("cmd.exe", wrapped);
    }

    private static string? ResolvePacExecutable()
    {
        // A real pac.exe (e.g. the dotnet global tool) on PATH can be launched directly.
        if (FindOnPath("pac.exe") is { } pacExe)
        {
            return pacExe;
        }

        // The MSI puts pac.launcher.exe on PATH; it resolves the installed version and environment.
        if (FindOnPath("pac.launcher.exe") is { } launcherOnPath)
        {
            return launcherOnPath;
        }

        // Deterministic MSI install location, used even when PATH is stale in this process.
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var msiRoot = Path.Combine(localAppData, "Microsoft", "PowerAppsCLI");

        var msiLauncher = Path.Combine(msiRoot, "pac.launcher.exe");
        if (File.Exists(msiLauncher))
        {
            return msiLauncher;
        }

        if (Directory.Exists(msiRoot))
        {
            var newestPacExe = Directory
                .EnumerateFiles(msiRoot, "pac.exe", SearchOption.AllDirectories)
                .Select(path => new FileInfo(path))
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .FirstOrDefault();
            if (newestPacExe is not null)
            {
                return newestPacExe.FullName;
            }
        }

        var dotnetTool = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".dotnet",
            "tools",
            "pac.exe");
        return File.Exists(dotnetTool) ? dotnetTool : null;
    }

    private static string? FindOnPath(string fileName)
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var candidate = Path.Combine(dir, fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch
            {
                // Ignore malformed PATH entries.
            }
        }

        return null;
    }

    private static string BuildNotFoundMessage(string fileName, string? workingDirectory, Exception exception)
    {
        if (string.Equals(fileName, "pac", StringComparison.OrdinalIgnoreCase))
        {
            return
                "Power Platform CLI (pac) was not found on PATH. Install the Windows MSI, then restart PPAC Workbench. " +
                "Microsoft install guide: https://learn.microsoft.com/en-us/power-platform/developer/howto/install-cli-msi. " +
                "After PAC is installed, use Update PAC to run 'pac install latest'.";
        }

        return
            $"Could not start '{fileName}' from '{workingDirectory ?? Environment.CurrentDirectory}': {exception.Message}";
    }
}

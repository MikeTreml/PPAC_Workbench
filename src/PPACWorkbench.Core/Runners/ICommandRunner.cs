namespace PPACWorkbench.Core.Runners;

public interface ICommandRunner
{
    Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        CancellationToken cancellationToken);

    /// <summary>
    /// Runs a command and streams each captured stdout/stderr line to <paramref name="output"/> as it
    /// arrives (in addition to the buffered result). Implementations that don't stream fall back to a
    /// normal buffered run.
    /// </summary>
    Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        IProgress<string>? output,
        CancellationToken cancellationToken) =>
        RunAsync(fileName, arguments, workingDirectory, cancellationToken);

    /// <summary>
    /// Runs an interactive command (e.g. a browser sign-in) without capturing output. Implementations
    /// that cannot run interactively fall back to a normal captured <see cref="RunAsync"/>.
    /// </summary>
    Task<CommandResult> RunInteractiveAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken) =>
        RunAsync("pac", arguments, null, cancellationToken);
}

namespace PPACWorkbench.Core.Runners;

public static class CommandRunnerExtensions
{
    /// <summary>
    /// Runs pac with streamed output and throws the standard typed failure on nonzero exit.
    /// </summary>
    public static async Task<CommandResult> RunPacOrThrowAsync(
        this ICommandRunner runner,
        IReadOnlyList<string> arguments,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync("pac", arguments, null, progress, cancellationToken);
        if (result.IndicatesFailure)
        {
            throw result.CreateFailureException();
        }

        return result;
    }
}

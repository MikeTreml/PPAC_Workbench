using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Tests;

public sealed class FakeCommandRunner(params CommandResult[] results) : ICommandRunner
{
    private readonly Queue<CommandResult> results = new(results);

    public List<(string FileName, IReadOnlyList<string> Arguments, string? WorkingDirectory)> Calls { get; } = [];

    public Task<CommandResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        CancellationToken cancellationToken)
    {
        Calls.Add((fileName, arguments, workingDirectory));
        if (results.TryDequeue(out var result))
        {
            return Task.FromResult(result with { FileName = fileName, Arguments = arguments });
        }

        return Task.FromResult(new CommandResult(
            fileName,
            arguments,
            0,
            "",
            "",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow));
    }
}

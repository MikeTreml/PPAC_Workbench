namespace PPACWorkbench.Core.Runners;

public sealed record CommandResult(
    string FileName,
    IReadOnlyList<string> Arguments,
    int ExitCode,
    string StandardOutput,
    string StandardError,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt)
{
    public bool Succeeded => ExitCode == 0;

    public TimeSpan Duration => FinishedAt - StartedAt;

    /// <summary>
    /// pac emits <c>Error: ...</c> on stdout while still exiting 0 for several conditions - most
    /// commonly "no auth profile". Exit code alone therefore misses real failures, so the first
    /// such line (from either stream) is treated as a failure signal. Note: <c>pac auth list</c>'s
    /// legitimate "No profiles were found" message has no <c>Error:</c> prefix, so an empty auth
    /// list is correctly NOT flagged here.
    /// </summary>
    public string? FirstErrorLine =>
        StandardError.Split('\n')
            .Concat(StandardOutput.Split('\n'))
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.StartsWith("Error:", StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the command failed by exit code or emitted a pac <c>Error:</c> line.</summary>
    public bool IndicatesFailure => !Succeeded || FirstErrorLine is not null;

    public string FailureMessage
    {
        get
        {
            if (FirstErrorLine is not null)
            {
                return FirstErrorLine;
            }

            var message = string.IsNullOrWhiteSpace(StandardError) ? StandardOutput : StandardError;
            return string.IsNullOrWhiteSpace(message) ? $"Command failed: {CommandLine}" : message.Trim();
        }
    }

    /// <summary>
    /// Exit code -1 with the runner's not-found message means pac itself could not be launched;
    /// callers use the distinct exception type to offer install guidance instead of a generic error.
    /// </summary>
    public InvalidOperationException CreateFailureException() =>
        ExitCode == -1 &&
        string.Equals(FileName, "pac", StringComparison.OrdinalIgnoreCase) &&
        StandardError.Contains("Power Platform CLI", StringComparison.OrdinalIgnoreCase)
            ? new PacCliNotFoundException(FailureMessage)
            : new InvalidOperationException(FailureMessage);

    public string CommandLine => $"{FileName} {string.Join(" ", Arguments.Select(QuoteIfNeeded))}";

    private static string QuoteIfNeeded(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "\"\"";
        }

        return value.Any(char.IsWhiteSpace) ? $"\"{value}\"" : value;
    }
}

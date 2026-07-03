using FluentAssertions;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Tests;

public sealed class PacCliRunnerTests
{
    [Fact]
    public void CommandResult_reports_success_only_for_zero_exit_code()
    {
        var result = new CommandResult(
            "pac",
            ["auth", "list"],
            1,
            "",
            "failed",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

        result.Succeeded.Should().BeFalse();
    }

    [Fact]
    public void IndicatesFailure_true_when_pac_prints_error_line_but_exits_zero()
    {
        // Observed real behavior: pac 2.8.1 with no auth profile prints "Error: No profiles were
        // found..." on stdout and still returns exit code 0.
        var result = new CommandResult(
            "pac",
            ["solution", "list"],
            0,
            "Microsoft PowerPlatform CLI\nError: No profiles were found on this computer.",
            "",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

        result.Succeeded.Should().BeTrue();
        result.IndicatesFailure.Should().BeTrue();
        result.FailureMessage.Should().Be("Error: No profiles were found on this computer.");
    }

    [Fact]
    public void IndicatesFailure_false_for_auth_list_no_profiles_message()
    {
        // pac auth list's legitimate empty state has no "Error:" prefix and must not be a failure.
        var result = new CommandResult(
            "pac",
            ["auth", "list"],
            0,
            "No profiles were found on this computer. Please run 'pac auth create' to create one.",
            "",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

        result.IndicatesFailure.Should().BeFalse();
    }

    [Fact]
    public void CommandResult_quotes_arguments_with_spaces()
    {
        var result = new CommandResult(
            "pac",
            ["package", "deploy", "--package", @"C:\Temp\Uni\Template Package.dll"],
            0,
            "",
            "",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

        result.CommandLine.Should().Contain("\"C:\\Temp\\Uni\\Template Package.dll\"");
    }
}

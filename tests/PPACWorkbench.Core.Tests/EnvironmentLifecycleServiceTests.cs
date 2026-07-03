using FluentAssertions;
using PPACWorkbench.Core.EnvironmentInventory;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Tests;

public sealed class EnvironmentLifecycleServiceTests
{
    [Fact]
    public async Task BackupAsync_builds_expected_arguments()
    {
        var runner = new FakeCommandRunner();

        await new EnvironmentLifecycleService(runner).BackupAsync(
            "env-1", "Before release", null, CancellationToken.None);

        runner.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(
            ["admin", "backup", "--environment", "env-1", "--label", "Before release"]);
    }

    [Fact]
    public async Task RestoreAsync_omits_target_when_restoring_in_place()
    {
        var runner = new FakeCommandRunner();

        await new EnvironmentLifecycleService(runner).RestoreAsync(
            new EnvironmentRestoreOptions("env-1", null, "latest"), null, CancellationToken.None);

        runner.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(
            ["admin", "restore", "--source-env", "env-1", "--selected-backup", "latest"]);
    }

    [Fact]
    public async Task CopyAsync_includes_type_and_targets()
    {
        var runner = new FakeCommandRunner();

        await new EnvironmentLifecycleService(runner).CopyAsync(
            new EnvironmentCopyOptions("env-1", "env-2", "FullCopy"), null, CancellationToken.None);

        runner.Calls.Should().ContainSingle().Which.Arguments.Should().Equal(
            ["admin", "copy", "--source-env", "env-1", "--target-env", "env-2", "--type", "FullCopy"]);
    }

    [Fact]
    public async Task Operations_throw_on_pac_failure()
    {
        var runner = new FakeCommandRunner(new CommandResult(
            "pac", [], 1, "", "Backup failed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));

        var act = () => new EnvironmentLifecycleService(runner)
            .BackupAsync("env-1", "label", null, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Backup failed");
    }
}

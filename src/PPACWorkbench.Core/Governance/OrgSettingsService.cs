using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Governance;

/// <summary>
/// Environment (organization) settings (<c>pac env list-settings / update-settings</c>).
/// </summary>
public sealed class OrgSettingsService(ICommandRunner runner)
{
    public Task<CommandResult> ListSettingsAsync(
        string environment, string? filter, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string> { "env", "list-settings", "--environment", environment };
        if (!string.IsNullOrWhiteSpace(filter))
        {
            args.AddRange(["--filter", filter]);
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }

    public Task<CommandResult> UpdateSettingAsync(
        string environment, string name, string value, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            ["env", "update-settings", "--environment", environment, "--name", name, "--value", value],
            progress,
            cancellationToken);
}

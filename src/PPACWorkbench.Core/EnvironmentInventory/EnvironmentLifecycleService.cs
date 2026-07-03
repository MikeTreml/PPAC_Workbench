using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.EnvironmentInventory;

public sealed record EnvironmentCreateOptions(
    string Name,
    string Type,
    string? Region = null,
    string? Currency = null,
    string? Language = null,
    string? Domain = null);

public sealed record EnvironmentCopyOptions(
    string SourceEnvironment,
    string TargetEnvironment,
    string Type,
    bool SkipAuditData = false);

public sealed record EnvironmentRestoreOptions(
    string SourceEnvironment,
    string? TargetEnvironment,
    string SelectedBackup);

public sealed record GroupAssignment(
    string Group,
    string GroupName,
    string Role,
    string TeamType,
    string MembershipType);

/// <summary>
/// Environment lifecycle and access operations (<c>pac admin ...</c>): backup/restore, copy,
/// create/reset/delete, and user/group role assignment.
/// </summary>
public sealed class EnvironmentLifecycleService(ICommandRunner runner)
{
    public Task<CommandResult> BackupAsync(
        string environment, string label, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            ["admin", "backup", "--environment", environment, "--label", label], progress, cancellationToken);

    public Task<CommandResult> ListBackupsAsync(
        string environment, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            ["admin", "list-backups", "--environment", environment], progress, cancellationToken);

    public Task<CommandResult> RestoreAsync(
        EnvironmentRestoreOptions options, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "admin", "restore",
            "--source-env", options.SourceEnvironment,
            "--selected-backup", options.SelectedBackup
        };
        if (!string.IsNullOrWhiteSpace(options.TargetEnvironment))
        {
            args.AddRange(["--target-env", options.TargetEnvironment]);
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }

    public Task<CommandResult> CopyAsync(
        EnvironmentCopyOptions options, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string>
        {
            "admin", "copy",
            "--source-env", options.SourceEnvironment,
            "--target-env", options.TargetEnvironment,
            "--type", options.Type
        };
        if (options.SkipAuditData)
        {
            args.Add("--skip-audit-data");
        }

        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }

    public Task<CommandResult> ResetAsync(
        string environment, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(["admin", "reset", "--environment", environment], progress, cancellationToken);

    public Task<CommandResult> CreateAsync(
        EnvironmentCreateOptions options, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var args = new List<string> { "admin", "create", "--name", options.Name, "--type", options.Type };
        AddIfPresent(args, "--region", options.Region);
        AddIfPresent(args, "--currency", options.Currency);
        AddIfPresent(args, "--language", options.Language);
        AddIfPresent(args, "--domain", options.Domain);
        return runner.RunPacOrThrowAsync(args, progress, cancellationToken);
    }

    public Task<CommandResult> DeleteAsync(
        string environment, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(["admin", "delete", "--environment", environment], progress, cancellationToken);

    public Task<CommandResult> AssignUserAsync(
        string environment, string user, string role, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            ["admin", "assign-user", "--environment", environment, "--user", user, "--role", role],
            progress,
            cancellationToken);

    public Task<CommandResult> AssignGroupAsync(
        string environment, GroupAssignment assignment, IProgress<string>? progress, CancellationToken cancellationToken) =>
        runner.RunPacOrThrowAsync(
            [
                "admin", "assign-group",
                "--environment", environment,
                "--group", assignment.Group,
                "--group-name", assignment.GroupName,
                "--role", assignment.Role,
                "--team-type", assignment.TeamType,
                "--membership-type", assignment.MembershipType
            ],
            progress,
            cancellationToken);

    private static void AddIfPresent(List<string> args, string option, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            args.AddRange([option, value]);
        }
    }
}

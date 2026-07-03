using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.EnvironmentInventory;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.App.ViewModels;

/// <summary>
/// Environment lifecycle and access page. Operations that act on one environment use the header
/// selection; copy/restore take the header selection as the source and a free-text target.
/// </summary>
public sealed partial class EnvironmentOpsViewModel(
    EnvironmentLifecycleService lifecycleService,
    WorkbenchSession session,
    RunHistoryStore historyStore) : OperationViewModel(session, historyStore)
{
    // Backup / restore
    [ObservableProperty]
    private string backupLabel = "";

    [ObservableProperty]
    private string restoreTargetEnvironment = "";

    [ObservableProperty]
    private string selectedBackup = "latest";

    // Copy
    [ObservableProperty]
    private string copyTargetEnvironment = "";

    [ObservableProperty]
    private string copyType = "MinimalCopy";

    public IReadOnlyList<string> CopyTypes { get; } = ["MinimalCopy", "FullCopy"];

    // Create
    [ObservableProperty]
    private string createName = "";

    [ObservableProperty]
    private string createType = "Sandbox";

    [ObservableProperty]
    private string createRegion = "";

    [ObservableProperty]
    private string createCurrency = "";

    [ObservableProperty]
    private string createLanguage = "";

    [ObservableProperty]
    private string createDomain = "";

    public IReadOnlyList<string> EnvironmentTypes { get; } =
        ["Sandbox", "Production", "Developer", "Trial", "Teams", "SubscriptionBasedTrial"];

    // Access
    [ObservableProperty]
    private string assignUser = "";

    [ObservableProperty]
    private string assignUserRole = "System Administrator";

    [ObservableProperty]
    private string assignGroup = "";

    [ObservableProperty]
    private string assignGroupName = "";

    [ObservableProperty]
    private string assignGroupRole = "";

    [ObservableProperty]
    private string assignTeamType = "AadSecurityGroup";

    [ObservableProperty]
    private string assignMembershipType = "Members";

    public IReadOnlyList<string> TeamTypes { get; } = ["Owner", "Access", "AadSecurityGroup", "AadOfficeGroup"];

    public IReadOnlyList<string> MembershipTypes { get; } = ["MembersAndGuests", "Members", "Owners", "Guests"];

    [RelayCommand]
    private async Task BackupAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(BackupLabel))
        {
            Status = "Enter a backup label";
            return;
        }

        Log($"> pac admin backup --environment {environment} --label {BackupLabel}");
        await RunOperationAsync("env.backup", "Taking environment backup", async ct =>
        {
            await lifecycleService.BackupAsync(environment, BackupLabel, CreateLogProgress(), ct);
            return $"Backup '{BackupLabel}' completed for {environment}";
        });
    }

    [RelayCommand]
    private async Task ListBackupsAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        Log($"> pac admin list-backups --environment {environment}");
        await RunOperationAsync("env.list-backups", "Listing backups", async ct =>
        {
            await lifecycleService.ListBackupsAsync(environment, CreateLogProgress(), ct);
            return $"Backups listed for {environment} - see log";
        });
    }

    [RelayCommand]
    private async Task RestoreAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        var target = string.IsNullOrWhiteSpace(RestoreTargetEnvironment) ? environment : RestoreTargetEnvironment;
        if (!Confirm($"Restore backup '{SelectedBackup}' of {environment} onto {target}?\n\nThe target environment's current data will be replaced."))
        {
            return;
        }

        Log($"> pac admin restore --source-env {environment} --selected-backup {SelectedBackup}" +
            (string.IsNullOrWhiteSpace(RestoreTargetEnvironment) ? "" : $" --target-env {RestoreTargetEnvironment}"));
        await RunOperationAsync("env.restore", "Restoring environment", async ct =>
        {
            await lifecycleService.RestoreAsync(
                new EnvironmentRestoreOptions(environment,
                    string.IsNullOrWhiteSpace(RestoreTargetEnvironment) ? null : RestoreTargetEnvironment,
                    SelectedBackup),
                CreateLogProgress(), ct);
            return $"Restore of {environment} completed";
        });
    }

    [RelayCommand]
    private async Task CopyAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(CopyTargetEnvironment))
        {
            Status = "Enter a target environment for the copy";
            return;
        }

        if (!Confirm($"Copy {environment} onto {CopyTargetEnvironment} ({CopyType})?\n\nThe target environment's current data will be replaced."))
        {
            return;
        }

        Log($"> pac admin copy --source-env {environment} --target-env {CopyTargetEnvironment} --type {CopyType}");
        await RunOperationAsync("env.copy", "Copying environment", async ct =>
        {
            await lifecycleService.CopyAsync(
                new EnvironmentCopyOptions(environment, CopyTargetEnvironment, CopyType),
                CreateLogProgress(), ct);
            return $"Copy to {CopyTargetEnvironment} completed";
        });
    }

    [RelayCommand]
    private async Task ResetAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (!Confirm($"Reset {environment}?\n\nAll data and customizations in the environment will be deleted."))
        {
            return;
        }

        Log($"> pac admin reset --environment {environment}");
        await RunOperationAsync("env.reset", "Resetting environment", async ct =>
        {
            await lifecycleService.ResetAsync(environment, CreateLogProgress(), ct);
            return $"Reset of {environment} completed";
        });
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (!Confirm($"Delete {environment} from the tenant?\n\nThis cannot be undone from this tool."))
        {
            return;
        }

        Log($"> pac admin delete --environment {environment}");
        await RunOperationAsync("env.delete", "Deleting environment", async ct =>
        {
            await lifecycleService.DeleteAsync(environment, CreateLogProgress(), ct);
            return $"Environment {environment} deleted";
        });
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (string.IsNullOrWhiteSpace(CreateName))
        {
            Status = "Enter a name for the new environment";
            return;
        }

        Log($"> pac admin create --name {CreateName} --type {CreateType}");
        await RunOperationAsync("env.create", "Creating environment", async ct =>
        {
            await lifecycleService.CreateAsync(
                new EnvironmentCreateOptions(
                    CreateName,
                    CreateType,
                    NullIfBlank(CreateRegion),
                    NullIfBlank(CreateCurrency),
                    NullIfBlank(CreateLanguage),
                    NullIfBlank(CreateDomain)),
                CreateLogProgress(), ct);
            return $"Environment '{CreateName}' created";
        });
    }

    [RelayCommand]
    private async Task AssignUserAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(AssignUser) || string.IsNullOrWhiteSpace(AssignUserRole))
        {
            Status = "Enter a user (UPN or object id) and a security role";
            return;
        }

        Log($"> pac admin assign-user --environment {environment} --user {AssignUser} --role {AssignUserRole}");
        await RunOperationAsync("env.assign-user", "Assigning user", async ct =>
        {
            await lifecycleService.AssignUserAsync(environment, AssignUser, AssignUserRole, CreateLogProgress(), ct);
            return $"Assigned {AssignUser} as '{AssignUserRole}' on {environment}";
        });
    }

    [RelayCommand]
    private async Task AssignGroupAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(AssignGroup) ||
            string.IsNullOrWhiteSpace(AssignGroupName) ||
            string.IsNullOrWhiteSpace(AssignGroupRole))
        {
            Status = "Enter group object id, group name, and a security role";
            return;
        }

        Log($"> pac admin assign-group --environment {environment} --group {AssignGroup} --group-name {AssignGroupName} --role {AssignGroupRole} --team-type {AssignTeamType} --membership-type {AssignMembershipType}");
        await RunOperationAsync("env.assign-group", "Assigning group", async ct =>
        {
            await lifecycleService.AssignGroupAsync(
                environment,
                new GroupAssignment(AssignGroup, AssignGroupName, AssignGroupRole, AssignTeamType, AssignMembershipType),
                CreateLogProgress(), ct);
            return $"Assigned group '{AssignGroupName}' as '{AssignGroupRole}' on {environment}";
        });
    }

    private static string? NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static bool Confirm(string message) =>
        MessageBox.Show(message, "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
}

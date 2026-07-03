using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.Governance;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class GovernanceViewModel(
    GovernanceService governanceService,
    OrgSettingsService orgSettingsService,
    WorkbenchSession session,
    RunHistoryStore historyStore) : OperationViewModel(session, historyStore)
{
    [ObservableProperty]
    private string protectionLevel = "Basic";

    [ObservableProperty]
    private string previewText = "";

    // Org settings
    [ObservableProperty]
    private string settingsFilter = "";

    [ObservableProperty]
    private string settingName = "";

    [ObservableProperty]
    private string settingValue = "";

    [RelayCommand]
    private void Preview()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        PreviewText = governanceService.Preview(environment, new GovernanceConfiguration(ProtectionLevel));
        Status = "Preview ready";
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(PreviewText))
        {
            Preview();
        }

        Log(PreviewText.Trim());
        await RunOperationAsync("governance.set-protection-level", "Applying governance setting", async ct =>
        {
            var output = await governanceService.SetProtectionLevelAsync(
                environment, new GovernanceConfiguration(ProtectionLevel), ct);
            foreach (var line in output.Where(line => !string.IsNullOrWhiteSpace(line)))
            {
                Log(line);
            }

            return $"Governance protectionLevel set to {ProtectionLevel}";
        });
    }

    [RelayCommand]
    private async Task ListSettingsAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        Log($"> pac env list-settings --environment {environment}" +
            (string.IsNullOrWhiteSpace(SettingsFilter) ? "" : $" --filter {SettingsFilter}"));
        await RunOperationAsync("governance.list-org-settings", "Listing environment settings", async ct =>
        {
            await orgSettingsService.ListSettingsAsync(
                environment,
                string.IsNullOrWhiteSpace(SettingsFilter) ? null : SettingsFilter,
                CreateLogProgress(), ct);
            return "Environment settings listed - see log";
        });
    }

    [RelayCommand]
    private async Task UpdateSettingAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(SettingName) || string.IsNullOrWhiteSpace(SettingValue))
        {
            Status = "Enter both the setting name and the new value";
            return;
        }

        Log($"> pac env update-settings --environment {environment} --name {SettingName} --value {SettingValue}");
        await RunOperationAsync("governance.update-org-setting", "Updating environment setting", async ct =>
        {
            await orgSettingsService.UpdateSettingAsync(environment, SettingName, SettingValue, CreateLogProgress(), ct);
            return $"Setting {SettingName} updated to {SettingValue}";
        });
    }
}

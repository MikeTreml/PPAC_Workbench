using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.FinOps;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class FinOpsToolsViewModel(
    NuGetFeedService feedService,
    UnifiedDevEnvironmentService udeService,
    DevBoxBootstrapService bootstrapService,
    WorkbenchSession session,
    RunHistoryStore historyStore) : OperationViewModel(session, historyStore)
{
    // Update NuGets
    [ObservableProperty]
    private string nugetFolder = "";

    [ObservableProperty]
    private string feedUrl = "https://pkgs.dev.azure.com/proenergyservices/_packaging/<feed-name>/nuget/v3/index.json";

    [ObservableProperty]
    private string personalAccessToken = "";

    [ObservableProperty]
    private string packagesConfigPath = "";

    public ObservableCollection<NuGetPackageFile> Packages { get; } = [];

    // Create UDE
    [ObservableProperty]
    private string udeDisplayName = "";

    [ObservableProperty]
    private string udeTemplateId = "D365_FinOps_Finance";

    [ObservableProperty]
    private string udeLocation = "unitedstates";

    [ObservableProperty]
    private string udeRegion = "";

    [ObservableProperty]
    private bool udeDemoData = true;

    [ObservableProperty]
    private int udeTimeoutMinutes = 90;

    [ObservableProperty]
    private string udeScriptPreview = "";

    public IReadOnlyList<string> UdeTemplates { get; } =
        UnifiedDevEnvironmentService.Templates.Select(template => template.Id).ToArray();

    // Dev box bootstrap
    [ObservableProperty]
    private string bootstrapFolder = DevBoxBootstrapService.DefaultScriptFolder;

    [ObservableProperty]
    private bool bootstrapCreateNew;

    [ObservableProperty]
    private string bootstrapDataverseUrl = "";

    [ObservableProperty]
    private string bootstrapVsEdition = "Community";

    [ObservableProperty]
    private string bootstrapAuthMethod = "Interactive";

    [ObservableProperty]
    private bool bootstrapInstallDgml = true;

    [ObservableProperty]
    private bool bootstrapInstallSevenZip = true;

    public IReadOnlyList<string> VsEditions { get; } = ["Community", "Professional", "Enterprise"];

    public IReadOnlyList<string> AuthMethods { get; } = ["Interactive", "DeviceCode"];

    /// <summary>Applies persisted defaults from the Settings page (initial load and every save).</summary>
    public void ApplySettings(Core.Settings.WorkbenchSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.NuGetFeedUrl))
        {
            FeedUrl = settings.NuGetFeedUrl;
        }

        if (!string.IsNullOrWhiteSpace(settings.PackagesConfigPath))
        {
            PackagesConfigPath = settings.PackagesConfigPath;
        }

        BootstrapFolder = string.IsNullOrWhiteSpace(settings.BootstrapScriptFolder)
            ? DevBoxBootstrapService.DefaultScriptFolder
            : settings.BootstrapScriptFolder;
    }

    [RelayCommand]
    private void BrowseNugetFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Select folder containing the update .nupkg files" };
        if (dialog.ShowDialog() == true)
        {
            NugetFolder = dialog.FolderName;
            ScanNugetFolder();
        }
    }

    [RelayCommand]
    private void ScanNugetFolder()
    {
        Packages.Clear();
        try
        {
            foreach (var package in NuGetFeedService.ScanFolder(NugetFolder))
            {
                Packages.Add(package);
            }

            Status = $"{Packages.Count} package(s) found";
        }
        catch (Exception ex)
        {
            Status = ex.Message;
            Log(ex.Message);
        }
    }

    [RelayCommand]
    private async Task PushPackagesAsync()
    {
        if (Packages.Count == 0)
        {
            Status = "Scan a folder with .nupkg files first";
            return;
        }

        if (string.IsNullOrWhiteSpace(FeedUrl) || FeedUrl.Contains("<feed-name>"))
        {
            Status = "Enter the Azure DevOps feed URL";
            return;
        }

        if (string.IsNullOrWhiteSpace(PersonalAccessToken))
        {
            Status = "Enter a PAT with Packaging read/write scope";
            return;
        }

        var packages = Packages.ToArray();
        Log($"> dotnet nuget push ({packages.Length} package(s)) --source {FeedUrl}");
        await RunOperationAsync("finops.push-nugets", "Pushing NuGet packages", async ct =>
        {
            await feedService.PushPackagesAsync(packages, FeedUrl, PersonalAccessToken, CreateLogProgress(), ct);
            return $"{packages.Length} package(s) pushed to feed";
        });
    }

    [RelayCommand]
    private void BrowsePackagesConfig()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "packages.config|packages.config|All files (*.*)|*.*",
            Title = "Select the pipeline's packages.config"
        };

        if (dialog.ShowDialog() == true)
        {
            PackagesConfigPath = dialog.FileName;
        }
    }

    [RelayCommand]
    private async Task UpdatePackagesConfigAsync()
    {
        if (Packages.Count == 0)
        {
            Status = "Scan a folder with .nupkg files first";
            return;
        }

        if (string.IsNullOrWhiteSpace(PackagesConfigPath))
        {
            Status = "Select the packages.config to update";
            return;
        }

        var packages = Packages.ToArray();
        await RunOperationAsync("finops.update-packages-config", "Updating packages.config", ct =>
        {
            var updated = NuGetFeedService.UpdatePackagesConfig(PackagesConfigPath, packages);
            return Task.FromResult($"{updated} package version(s) updated in {PackagesConfigPath}");
        });
    }

    private UnifiedDevEnvironmentOptions BuildUdeOptions() => new(
        string.IsNullOrWhiteSpace(UdeDisplayName) ? "<display name>" : UdeDisplayName,
        UdeTemplateId,
        UdeLocation,
        string.IsNullOrWhiteSpace(UdeRegion) ? null : UdeRegion,
        UdeDemoData,
        UdeTimeoutMinutes);

    [RelayCommand]
    private void PreviewUdeScript() => UdeScriptPreview = udeService.BuildScript(BootstrapFolder, BuildUdeOptions());

    [RelayCommand]
    private async Task CreateUdeAsync()
    {
        if (string.IsNullOrWhiteSpace(UdeDisplayName))
        {
            Status = "Enter a display name for the new environment";
            return;
        }

        if (UdeDisplayName.Length > 18)
        {
            Status = "Display name must be 18 characters or fewer";
            return;
        }

        var options = BuildUdeOptions();
        UdeScriptPreview = udeService.BuildScript(BootstrapFolder, options);
        Log($"> Invoke-PPEnvironmentProvisioning '{UdeDisplayName}' ({UdeTemplateId}, {UdeLocation}) - provisioning typically takes 1-3 hours");
        await RunOperationAsync("finops.create-ude", "Creating unified dev environment", async ct =>
        {
            await udeService.CreateAsync(BootstrapFolder, options, CreateLogProgress(), ct);
            return $"UDE '{UdeDisplayName}' provisioning finished - see log for the environment URL";
        });
    }

    [RelayCommand]
    private async Task LaunchBootstrapAsync()
    {
        if (!BootstrapCreateNew && string.IsNullOrWhiteSpace(BootstrapDataverseUrl))
        {
            BootstrapDataverseUrl = SelectedEnvironment?.EnvironmentUrl ?? "";
        }

        if (!BootstrapCreateNew && string.IsNullOrWhiteSpace(BootstrapDataverseUrl))
        {
            Status = "Enter a Dataverse URL or select an environment in the header";
            return;
        }

        var arguments = DevBoxBootstrapService.BuildArguments(new DevBoxBootstrapOptions(
            BootstrapCreateNew,
            BootstrapDataverseUrl,
            BootstrapVsEdition,
            BootstrapAuthMethod,
            UdeTemplateId,
            UdeDisplayName,
            UdeLocation,
            string.IsNullOrWhiteSpace(UdeRegion) ? null : UdeRegion,
            UdeDemoData,
            UdeTimeoutMinutes,
            BootstrapInstallDgml,
            BootstrapInstallSevenZip));

        Log($"> powershell -File Bootstrap-UnifiedDev.ps1 {string.Join(" ", arguments)}");
        await RunOperationAsync("finops.bootstrap", "Running dev box bootstrap", async ct =>
        {
            var exitCode = await bootstrapService.LaunchElevatedAsync(BootstrapFolder, arguments, CreateLogProgress(), ct);
            return exitCode == 0
                ? "Bootstrap completed - see the What's Next guide in the log"
                : $"Bootstrap exited with code {exitCode} - check the log";
        });
    }

    [RelayCommand]
    private async Task VerifyBootstrapAsync()
    {
        Log("> powershell -File Bootstrap-UnifiedDev.ps1 -Verify");
        await RunOperationAsync("finops.bootstrap-verify", "Verifying dev box setup", async ct =>
        {
            var result = await bootstrapService.VerifyAsync(BootstrapFolder, CreateLogProgress(), ct);
            return result.Succeeded ? "Verification passed" : "Verification reported issues - see log";
        });
    }

    [RelayCommand]
    private async Task ResetBootstrapAsync()
    {
        Log("> powershell -File Bootstrap-UnifiedDev.ps1 -Reset (confirm in the elevated console window)");
        await RunOperationAsync("finops.bootstrap-reset", "Resetting dev box setup", async ct =>
        {
            var exitCode = await bootstrapService.LaunchElevatedAsync(BootstrapFolder, ["-Reset"], CreateLogProgress(), ct);
            return exitCode == 0 ? "Reset completed" : $"Reset exited with code {exitCode} - check the log";
        });
    }

    [RelayCommand]
    private void OpenLatestLog()
    {
        var logDir = DevBoxBootstrapService.ResolveLogDirectory(BootstrapFolder);
        var log = DevBoxBootstrapService.FindLatestLog(logDir, DateTime.MinValue);
        if (log is null)
        {
            Status = $"No bootstrap logs found in {logDir}";
            return;
        }

        Process.Start(new ProcessStartInfo(log) { UseShellExecute = true });
    }
}

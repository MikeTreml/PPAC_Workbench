using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PPACWorkbench.Core.Settings;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class SettingsViewModel(SettingsStore settingsStore) : ViewModelBase
{
    /// <summary>Raised with the effective settings after a successful load or save, so pages
    /// consuming these values as defaults (e.g. Unified Packages) stay in sync.</summary>
    public event Action<WorkbenchSettings>? SettingsChanged;

    [ObservableProperty]
    private string modelUtilPath = @"C:\AOSService\PackagesLocalDirectory\bin\ModelUtil.exe";

    [ObservableProperty]
    private string unifiedOutputPath = @"C:\Temp\Uni";

    [ObservableProperty]
    private string tenantId = "";

    [ObservableProperty]
    private string clientId = "";

    [ObservableProperty]
    private bool useServicePrincipal;

    [ObservableProperty]
    private string nuGetFeedUrl = "";

    [ObservableProperty]
    private string packagesConfigPath = "";

    [ObservableProperty]
    private string bootstrapScriptFolder = "";

    [RelayCommand]
    private async Task LoadAsync()
    {
        SetBusy("Loading settings");
        try
        {
            var settings = await settingsStore.LoadAsync(CancellationToken.None);
            ModelUtilPath = settings.ModelUtilPath;
            UnifiedOutputPath = settings.UnifiedOutputPath;
            TenantId = settings.TenantId ?? "";
            ClientId = settings.ClientId ?? "";
            UseServicePrincipal = settings.UseServicePrincipal;
            NuGetFeedUrl = settings.NuGetFeedUrl ?? "";
            PackagesConfigPath = settings.PackagesConfigPath ?? "";
            BootstrapScriptFolder = settings.BootstrapScriptFolder ?? "";
            Status = "Settings loaded";
            SettingsChanged?.Invoke(settings);
        }
        catch (Exception ex)
        {
            Status = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        SetBusy("Saving settings");
        try
        {
            var settings = new WorkbenchSettings
            {
                ModelUtilPath = ModelUtilPath,
                UnifiedOutputPath = UnifiedOutputPath,
                TenantId = string.IsNullOrWhiteSpace(TenantId) ? null : TenantId,
                ClientId = string.IsNullOrWhiteSpace(ClientId) ? null : ClientId,
                UseServicePrincipal = UseServicePrincipal,
                NuGetFeedUrl = string.IsNullOrWhiteSpace(NuGetFeedUrl) ? null : NuGetFeedUrl,
                PackagesConfigPath = string.IsNullOrWhiteSpace(PackagesConfigPath) ? null : PackagesConfigPath,
                BootstrapScriptFolder = string.IsNullOrWhiteSpace(BootstrapScriptFolder) ? null : BootstrapScriptFolder
            };
            await settingsStore.SaveAsync(settings, CancellationToken.None);
            Status = "Settings saved";
            SettingsChanged?.Invoke(settings);
        }
        catch (Exception ex)
        {
            Status = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}

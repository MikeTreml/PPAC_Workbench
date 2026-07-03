using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.Packages;
using PPACWorkbench.Core.RunHistory;
using PPACWorkbench.Core.Settings;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class UnifiedPackagesViewModel(
    UnifiedPackageService packageService,
    WorkbenchSession session,
    RunHistoryStore historyStore) : ViewModelBase
{
    [ObservableProperty]
    private string deployableZipPath = "";

    [ObservableProperty]
    private string unifiedOutputPath = @"C:\Temp\Uni";

    [ObservableProperty]
    private string modelUtilPath = @"C:\AOSService\PackagesLocalDirectory\bin\ModelUtil.exe";

    [ObservableProperty]
    private bool cleanOutputAfterSuccess = true;

    /// <summary>Applies persisted defaults from the Settings page (initial load and every save).</summary>
    public void ApplySettings(WorkbenchSettings settings)
    {
        ModelUtilPath = settings.ModelUtilPath;
        UnifiedOutputPath = settings.UnifiedOutputPath;
    }

    [RelayCommand]
    private void BrowseZip()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "ZIP files (*.zip)|*.zip",
            Title = "Select AX Deployable Runtime ZIP"
        };

        if (dialog.ShowDialog() == true)
        {
            DeployableZipPath = dialog.FileName;
        }
    }

    [RelayCommand]
    private async Task ConvertAndDeployAsync()
    {
        if (string.IsNullOrWhiteSpace(DeployableZipPath))
        {
            Status = "Select a deployable ZIP first";
            session.AppendLog(Status);
            return;
        }

        if (session.SelectedEnvironment is null)
        {
            Status = "Select an environment first";
            session.AppendLog(Status);
            return;
        }

        var environmentUrlOrId = session.SelectedEnvironment.EnvironmentUrl ?? session.SelectedEnvironment.EnvironmentId;

        SetBusy("Converting and deploying unified package");
        var started = DateTimeOffset.UtcNow;
        var succeeded = false;
        var summary = "";

        try
        {
            session.AppendLog($"> {ModelUtilPath} -convertToUnifiedPackage -file={DeployableZipPath} -outputpath={UnifiedOutputPath}");
            session.AppendLog($"> pac package deploy --logConsole --environment {environmentUrlOrId} --package {Path.Combine(UnifiedOutputPath, "TemplatePackage.dll")}");

            await packageService.ConvertAndDeployAsync(
                new PackageDeployOptions(
                    DeployableZipPath,
                    UnifiedOutputPath,
                    ModelUtilPath,
                    environmentUrlOrId,
                    CleanOutputAfterSuccess),
                CancellationToken.None);

            succeeded = true;
            summary = "Unified package deployed";
            Status = summary;
            session.AppendLog(summary);
        }
        catch (Exception ex)
        {
            summary = ex.Message;
            Status = "Unified package deploy failed";
            session.AppendLog(ex.Message);
        }
        finally
        {
            await historyStore.AppendAsync(new RunRecord(
                Guid.NewGuid(),
                "packages.deploy-unified",
                session.SelectedEnvironment?.EnvironmentId ?? environmentUrlOrId,
                started,
                DateTimeOffset.UtcNow,
                succeeded,
                summary,
                ""),
                CancellationToken.None);
            IsBusy = false;
        }
    }
}

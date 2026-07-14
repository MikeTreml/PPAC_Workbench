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
    DeployPreflightService preflightService,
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

    [ObservableProperty]
    private string packageDllPath = "";

    [ObservableProperty]
    private string artifactZipPath = "";

    /// <summary>Applies persisted defaults from the Settings page (initial load and every save).</summary>
    public void ApplySettings(WorkbenchSettings settings)
    {
        ModelUtilPath = settings.ModelUtilPath;
        UnifiedOutputPath = settings.UnifiedOutputPath;
    }

    [RelayCommand]
    private async Task PreflightAsync()
    {
        if (session.SelectedEnvironment is null)
        {
            Status = "Select an environment first";
            session.AppendLog(Status);
            return;
        }

        var environmentUrlOrId = session.SelectedEnvironment.EnvironmentUrl ?? session.SelectedEnvironment.EnvironmentId;

        SetBusy("Running deploy preflight check");
        var started = DateTimeOffset.UtcNow;
        var succeeded = false;
        var summary = "";

        try
        {
            session.AppendLog($"> pac org who --environment {environmentUrlOrId}");
            var result = await preflightService.RunAsync(
                environmentUrlOrId,
                new Progress<string>(session.AppendLog),
                CancellationToken.None);

            succeeded = true;
            var roles = result.Roles.Count > 0 ? string.Join(", ", result.Roles) : "none found";
            summary = result.HasSystemAdministrator
                ? $"Preflight OK - {result.UserEmail} has System Administrator"
                : $"Preflight WARNING - {result.UserEmail} roles: {roles} (no System Administrator)";
            Status = summary;
            session.AppendLog(summary);
        }
        catch (Exception ex)
        {
            summary = ex.Message;
            Status = "Preflight check failed";
            session.AppendLog(ex.Message);
        }
        finally
        {
            await historyStore.AppendAsync(new RunRecord(
                Guid.NewGuid(),
                "packages.preflight",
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
    private void BrowseDll()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "DLL files (*.dll)|*.dll",
            Title = "Select Unified Package DLL"
        };

        if (Directory.Exists(UnifiedOutputPath))
        {
            dialog.InitialDirectory = UnifiedOutputPath;
        }

        if (dialog.ShowDialog() == true)
        {
            PackageDllPath = dialog.FileName;
        }
    }

    [RelayCommand]
    private void BrowseArtifactZip()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "ZIP files (*.zip)|*.zip",
            Title = "Select Unified Package Artifact ZIP (e.g. PPACDeployablePackage)"
        };

        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (Directory.Exists(downloads))
        {
            dialog.InitialDirectory = downloads;
        }

        if (dialog.ShowDialog() == true)
        {
            ArtifactZipPath = dialog.FileName;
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
                new Progress<string>(session.AppendLog),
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

    [RelayCommand]
    private async Task DeployDllAsync()
    {
        if (string.IsNullOrWhiteSpace(PackageDllPath))
        {
            Status = "Select a package DLL first";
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

        SetBusy("Deploying unified package DLL");
        var started = DateTimeOffset.UtcNow;
        var succeeded = false;
        var summary = "";

        try
        {
            session.AppendLog($"> pac package deploy --logConsole --environment {environmentUrlOrId} --package {PackageDllPath}");

            await packageService.DeployPackageAsync(
                PackageDllPath,
                environmentUrlOrId,
                new Progress<string>(session.AppendLog),
                CancellationToken.None);

            succeeded = true;
            summary = "Unified package DLL deployed";
            Status = summary;
            session.AppendLog(summary);
        }
        catch (Exception ex)
        {
            summary = ex.Message;
            Status = "Unified package DLL deploy failed";
            session.AppendLog(ex.Message);
        }
        finally
        {
            await historyStore.AppendAsync(new RunRecord(
                Guid.NewGuid(),
                "packages.deploy-dll",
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

    [RelayCommand]
    private async Task DeployArtifactAsync()
    {
        if (string.IsNullOrWhiteSpace(ArtifactZipPath))
        {
            Status = "Select an artifact ZIP first";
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

        SetBusy("Deploying unified package artifact");
        var started = DateTimeOffset.UtcNow;
        var succeeded = false;
        var summary = "";

        try
        {
            session.AppendLog($"> deploy artifact {ArtifactZipPath} to {environmentUrlOrId}");

            await packageService.DeployPackageArchiveAsync(
                ArtifactZipPath,
                environmentUrlOrId,
                new Progress<string>(session.AppendLog),
                CancellationToken.None);

            succeeded = true;
            summary = "Unified package artifact deployed";
            Status = summary;
            session.AppendLog(summary);
        }
        catch (Exception ex)
        {
            summary = ex.Message;
            Status = "Unified package artifact deploy failed";
            session.AppendLog(ex.Message);
        }
        finally
        {
            await historyStore.AppendAsync(new RunRecord(
                Guid.NewGuid(),
                "packages.deploy-artifact",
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

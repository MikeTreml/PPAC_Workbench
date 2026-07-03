using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.RunHistory;
using PPACWorkbench.Core.Solutions;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class SolutionsViewModel(
    SolutionService solutionService,
    WorkbenchSession session,
    RunHistoryStore historyStore) : OperationViewModel(session, historyStore)
{
    public ObservableCollection<SolutionRecord> Solutions { get; } = [];

    [ObservableProperty]
    private SolutionRecord? selectedSolution;

    [ObservableProperty]
    private bool includeSystemSolutions;

    // Export
    [ObservableProperty]
    private string exportFolder = @"C:\Temp\Solutions";

    [ObservableProperty]
    private bool exportManaged;

    // Import
    [ObservableProperty]
    private string importZipPath = "";

    [ObservableProperty]
    private bool activatePlugins = true;

    [ObservableProperty]
    private bool forceOverwrite;

    [ObservableProperty]
    private bool publishChanges;

    [ObservableProperty]
    private bool stageAndUpgrade;

    // Versioning
    [ObservableProperty]
    private string newVersion = "";

    // Checker
    [ObservableProperty]
    private string checkZipPath = "";

    [ObservableProperty]
    private string checkOutputDirectory = @"C:\Temp\SolutionChecker";

    // Pack / unpack
    [ObservableProperty]
    private string packZipPath = "";

    [ObservableProperty]
    private string packFolder = "";

    [ObservableProperty]
    private string packageType = "Unmanaged";

    public IReadOnlyList<string> PackageTypes { get; } = ["Unmanaged", "Managed", "Both"];

    // Add component
    [ObservableProperty]
    private string componentName = "";

    [ObservableProperty]
    private string componentType = "";

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        Log($"> pac solution list --environment {environment}");
        await RunOperationAsync("solutions.list", "Loading solutions", async ct =>
        {
            var rows = await solutionService.ListAsync(environment, IncludeSystemSolutions, ct);
            Solutions.Clear();
            foreach (var row in rows)
            {
                Solutions.Add(row);
            }

            return $"Loaded {rows.Count} solution(s)";
        });
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (RequireEnvironment() is not { } environment || RequireSelectedSolution() is not { } solution)
        {
            return;
        }

        var path = Path.Combine(ExportFolder, $"{solution.UniqueName}{(ExportManaged ? "_managed" : "")}.zip");
        Directory.CreateDirectory(ExportFolder);

        Log($"> pac solution export --environment {environment} --name {solution.UniqueName} --path {path}" +
            (ExportManaged ? " --managed" : "") + " --overwrite");
        await RunOperationAsync("solutions.export", "Exporting solution", async ct =>
        {
            await solutionService.ExportAsync(
                new SolutionExportOptions(environment, solution.UniqueName, path, ExportManaged),
                CreateLogProgress(), ct);
            return $"Exported {solution.UniqueName} to {path}";
        }, path);
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(ImportZipPath))
        {
            Status = "Select a solution zip to import";
            return;
        }

        Log($"> pac solution import --environment {environment} --path {ImportZipPath}");
        await RunOperationAsync("solutions.import", "Importing solution", async ct =>
        {
            await solutionService.ImportAsync(
                new SolutionImportOptions(
                    environment,
                    ImportZipPath,
                    ActivatePlugins,
                    ForceOverwrite,
                    PublishChanges,
                    StageAndUpgrade),
                CreateLogProgress(), ct);
            return $"Imported {Path.GetFileName(ImportZipPath)}";
        });
    }

    [RelayCommand]
    private async Task UpgradeAsync()
    {
        if (RequireEnvironment() is not { } environment || RequireSelectedSolution() is not { } solution)
        {
            return;
        }

        Log($"> pac solution upgrade --environment {environment} --solution-name {solution.UniqueName}");
        await RunOperationAsync("solutions.upgrade", "Applying solution upgrade", async ct =>
        {
            await solutionService.UpgradeAsync(environment, solution.UniqueName, CreateLogProgress(), ct);
            return $"Upgrade applied for {solution.UniqueName}";
        });
    }

    [RelayCommand]
    private async Task GetVersionAsync()
    {
        if (RequireEnvironment() is not { } environment || RequireSelectedSolution() is not { } solution)
        {
            return;
        }

        Log($"> pac solution online-version --environment {environment} --solution-name {solution.UniqueName}");
        await RunOperationAsync("solutions.get-version", "Reading online version", async ct =>
        {
            var result = await solutionService.GetOnlineVersionAsync(environment, solution.UniqueName, CreateLogProgress(), ct);
            var text = result.StandardOutput.Trim();
            return string.IsNullOrWhiteSpace(text)
                ? $"Online version read for {solution.UniqueName} - see log"
                : $"{solution.UniqueName}: {text}";
        });
    }

    [RelayCommand]
    private async Task SetVersionAsync()
    {
        if (RequireEnvironment() is not { } environment || RequireSelectedSolution() is not { } solution)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(NewVersion))
        {
            Status = "Enter the new version (e.g. 1.2.0.0)";
            return;
        }

        Log($"> pac solution online-version --environment {environment} --solution-name {solution.UniqueName} --solution-version {NewVersion}");
        await RunOperationAsync("solutions.set-version", "Setting online version", async ct =>
        {
            await solutionService.SetOnlineVersionAsync(environment, solution.UniqueName, NewVersion, CreateLogProgress(), ct);
            return $"{solution.UniqueName} version set to {NewVersion}";
        });
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (RequireEnvironment() is not { } environment || RequireSelectedSolution() is not { } solution)
        {
            return;
        }

        if (MessageBox.Show(
                $"Delete solution {solution.UniqueName} from {environment}?",
                "Confirm",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        Log($"> pac solution delete --environment {environment} --solution-name {solution.UniqueName}");
        await RunOperationAsync("solutions.delete", "Deleting solution", async ct =>
        {
            await solutionService.DeleteAsync(environment, solution.UniqueName, CreateLogProgress(), ct);
            return $"Deleted {solution.UniqueName}";
        });
    }

    [RelayCommand]
    private async Task PublishAllAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        Log($"> pac solution publish --environment {environment}");
        await RunOperationAsync("solutions.publish-all", "Publishing all customizations", async ct =>
        {
            await solutionService.PublishAllAsync(environment, CreateLogProgress(), ct);
            return "All customizations published";
        });
    }

    [RelayCommand]
    private async Task CheckAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(CheckZipPath))
        {
            Status = "Select a solution zip to check";
            return;
        }

        if (!string.IsNullOrWhiteSpace(CheckOutputDirectory))
        {
            Directory.CreateDirectory(CheckOutputDirectory);
        }

        Log($"> pac solution check --environment {environment} --path {CheckZipPath}");
        await RunOperationAsync("solutions.check", "Running solution checker", async ct =>
        {
            await solutionService.CheckAsync(
                new SolutionCheckOptions(environment, CheckZipPath,
                    string.IsNullOrWhiteSpace(CheckOutputDirectory) ? null : CheckOutputDirectory),
                CreateLogProgress(), ct);
            return $"Solution check completed for {Path.GetFileName(CheckZipPath)}";
        }, CheckOutputDirectory);
    }

    [RelayCommand]
    private async Task PackAsync()
    {
        if (!ValidatePackInputs())
        {
            return;
        }

        Log($"> pac solution pack --zipfile {PackZipPath} --folder {PackFolder} --packagetype {PackageType}");
        await RunOperationAsync("solutions.pack", "Packing solution", async ct =>
        {
            await solutionService.PackAsync(
                new SolutionPackOptions(PackZipPath, PackFolder, PackageType), CreateLogProgress(), ct);
            return $"Packed {PackFolder} into {PackZipPath}";
        });
    }

    [RelayCommand]
    private async Task UnpackAsync()
    {
        if (!ValidatePackInputs())
        {
            return;
        }

        Log($"> pac solution unpack --zipfile {PackZipPath} --folder {PackFolder} --packagetype {PackageType}");
        await RunOperationAsync("solutions.unpack", "Unpacking solution", async ct =>
        {
            await solutionService.UnpackAsync(
                new SolutionPackOptions(PackZipPath, PackFolder, PackageType), CreateLogProgress(), ct);
            return $"Unpacked {PackZipPath} into {PackFolder}";
        });
    }

    [RelayCommand]
    private async Task AddComponentAsync()
    {
        if (RequireEnvironment() is not { } environment || RequireSelectedSolution() is not { } solution)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(ComponentName) || string.IsNullOrWhiteSpace(ComponentType))
        {
            Status = "Enter the component schema name/id and component type";
            return;
        }

        Log($"> pac solution add-solution-component --environment {environment} --solutionUniqueName {solution.UniqueName} --component {ComponentName} --componentType {ComponentType}");
        await RunOperationAsync("solutions.add-component", "Adding solution component", async ct =>
        {
            await solutionService.AddComponentAsync(
                environment,
                new SolutionComponentAddition(solution.UniqueName, ComponentName, ComponentType),
                CreateLogProgress(), ct);
            return $"Added {ComponentName} to {solution.UniqueName}";
        });
    }

    [RelayCommand]
    private void BrowseImportZip() => BrowseZipInto(path => ImportZipPath = path);

    [RelayCommand]
    private void BrowseCheckZip() => BrowseZipInto(path => CheckZipPath = path);

    [RelayCommand]
    private void BrowsePackZip() => BrowseZipInto(path => PackZipPath = path, mustExist: false);

    [RelayCommand]
    private void BrowsePackFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Select solution source folder" };
        if (dialog.ShowDialog() == true)
        {
            PackFolder = dialog.FolderName;
        }
    }

    private SolutionRecord? RequireSelectedSolution()
    {
        if (SelectedSolution is null)
        {
            Status = "Select a solution in the grid first";
            Log(Status);
        }

        return SelectedSolution;
    }

    private bool ValidatePackInputs()
    {
        if (string.IsNullOrWhiteSpace(PackZipPath) || string.IsNullOrWhiteSpace(PackFolder))
        {
            Status = "Enter both the solution zip path and the source folder";
            return false;
        }

        return true;
    }

    private static void BrowseZipInto(Action<string> assign, bool mustExist = true)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Solution ZIP (*.zip)|*.zip|All files (*.*)|*.*",
            CheckFileExists = mustExist
        };
        if (dialog.ShowDialog() == true)
        {
            assign(dialog.FileName);
        }
    }
}

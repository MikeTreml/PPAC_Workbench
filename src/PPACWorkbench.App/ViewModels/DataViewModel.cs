using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.Data;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class DataViewModel(
    DataMigrationService dataService,
    WorkbenchSession session,
    RunHistoryStore historyStore) : OperationViewModel(session, historyStore)
{
    // Export
    [ObservableProperty]
    private string schemaFilePath = "";

    [ObservableProperty]
    private string exportDataFilePath = @"C:\Temp\data.zip";

    [ObservableProperty]
    private bool overwriteDataFile = true;

    // Import
    [ObservableProperty]
    private string importDataPath = "";

    [ObservableProperty]
    private string connectionCount = "";

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(SchemaFilePath))
        {
            Status = "Select a schema file (created with the Configuration Migration Tool)";
            return;
        }

        Log($"> pac data export --environment {environment} --schemaFile {SchemaFilePath} --dataFile {ExportDataFilePath}");
        await RunOperationAsync("data.export", "Exporting data", async ct =>
        {
            await dataService.ExportAsync(
                environment,
                SchemaFilePath,
                string.IsNullOrWhiteSpace(ExportDataFilePath) ? null : ExportDataFilePath,
                OverwriteDataFile,
                CreateLogProgress(), ct);
            return $"Data exported to {ExportDataFilePath}";
        }, ExportDataFilePath);
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(ImportDataPath))
        {
            Status = "Select a data zip (or directory) to import";
            return;
        }

        int? connections = int.TryParse(ConnectionCount, out var parsed) && parsed > 0 ? parsed : null;

        Log($"> pac data import --environment {environment} --data {ImportDataPath}");
        await RunOperationAsync("data.import", "Importing data", async ct =>
        {
            await dataService.ImportAsync(environment, ImportDataPath, connections, CreateLogProgress(), ct);
            return $"Data imported from {Path.GetFileName(ImportDataPath)}";
        });
    }

    [RelayCommand]
    private void BrowseSchemaFile()
    {
        var dialog = new OpenFileDialog { Filter = "Schema XML (*.xml)|*.xml|All files (*.*)|*.*" };
        if (dialog.ShowDialog() == true)
        {
            SchemaFilePath = dialog.FileName;
        }
    }

    [RelayCommand]
    private void BrowseImportData()
    {
        var dialog = new OpenFileDialog { Filter = "Data ZIP (*.zip)|*.zip|All files (*.*)|*.*" };
        if (dialog.ShowDialog() == true)
        {
            ImportDataPath = dialog.FileName;
        }
    }
}

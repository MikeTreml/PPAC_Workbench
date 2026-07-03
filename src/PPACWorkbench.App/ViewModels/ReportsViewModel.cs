using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.Applications;
using PPACWorkbench.Core.EnvironmentInventory;
using PPACWorkbench.Core.Reports;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class ReportsViewModel(
    EnvironmentService environmentService,
    ApplicationService applicationService,
    CsvReportService csvReportService,
    WorkbenchSession session,
    RunHistoryStore historyStore) : ViewModelBase
{
    [ObservableProperty]
    private string outputCsvPath = @"C:\Temp\EnvApps.csv";

    [ObservableProperty]
    private string installState = "All";

    [ObservableProperty]
    private bool currentEnvironmentOnly = true;

    public IReadOnlyList<string> InstallStates { get; } = ["All", "Installed", "NotInstalled"];

    [RelayCommand]
    private async Task ExportAsync()
    {
        SetBusy("Exporting app matrix");
        var started = DateTimeOffset.UtcNow;
        var succeeded = false;
        var summary = "";

        try
        {
            IReadOnlyList<EnvironmentRecord> environments;
            if (CurrentEnvironmentOnly && session.SelectedEnvironment is not null)
            {
                environments = [session.SelectedEnvironment];
            }
            else
            {
                environments = await environmentService.ListAsync(CancellationToken.None);
            }

            var appsByEnvironment = new Dictionary<string, IReadOnlyList<ApplicationPackage>>();
            foreach (var environment in environments)
            {
                session.AppendLog($"Loading applications for {environment.Label}");

                // 'All' goes through the two-call union so the InstallState column is real
                // per-app state, not the query's fallback value.
                appsByEnvironment[environment.EnvironmentId] =
                    string.Equals(InstallState, "All", StringComparison.OrdinalIgnoreCase)
                        ? await applicationService.ListAllAsync(environment.EnvironmentId, CancellationToken.None)
                        : await applicationService.ListAsync(environment.EnvironmentId, InstallState, CancellationToken.None);
            }

            var directory = Path.GetDirectoryName(OutputCsvPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllTextAsync(
                OutputCsvPath,
                csvReportService.WriteEnvironmentApps(environments, appsByEnvironment),
                CancellationToken.None);

            succeeded = true;
            summary = $"Exported app matrix to {OutputCsvPath}";
            Status = summary;
            session.AppendLog(summary);
        }
        catch (Exception ex)
        {
            summary = ex.Message;
            Status = "Report export failed";
            session.AppendLog(ex.Message);
        }
        finally
        {
            await historyStore.AppendAsync(new RunRecord(
                Guid.NewGuid(),
                "reports.environment-apps",
                session.SelectedEnvironment?.EnvironmentId ?? "",
                started,
                DateTimeOffset.UtcNow,
                succeeded,
                summary,
                OutputCsvPath),
                CancellationToken.None);
            IsBusy = false;
        }
    }
}

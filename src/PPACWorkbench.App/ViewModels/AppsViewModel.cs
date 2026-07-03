using System.Collections;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.Applications;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class AppsViewModel(
    ApplicationService applicationService,
    WorkbenchSession session,
    RunHistoryStore historyStore) : ViewModelBase
{
    // Full inventory pulled once with installState=All; the left grid is filtered from this.
    private readonly List<ApplicationPackageRow> allApps = [];

    [ObservableProperty]
    private string selectedInstallState = "NotInstalled";

    [ObservableProperty]
    private string pastedUpdateList = "";

    public IReadOnlyList<string> InstallStates { get; } = ["NotInstalled", "Installed", "All"];

    /// <summary>Left grid: every app matching the install-state filter that is not already queued.</summary>
    public ObservableCollection<ApplicationPackageRow> AvailableApps { get; } = [];

    /// <summary>Right grid: the install/update queue, executed top-to-bottom in this order.</summary>
    public ObservableCollection<ApplicationPackageRow> QueuedApps { get; } = [];

    public string QueueCountText => $"{QueuedApps.Count} queued";

    partial void OnSelectedInstallStateChanged(string value) => RebuildAvailable();

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (session.SelectedEnvironment is null)
        {
            Status = "Select an environment first";
            session.AppendLog(Status);
            return;
        }

        SetBusy("Loading applications");
        try
        {
            var environmentId = session.SelectedEnvironment.EnvironmentId;
            var progress = new Progress<string>(session.AppendLog);
            var combined = await applicationService.ListAllAsync(environmentId, CancellationToken.None, progress);

            allApps.Clear();
            allApps.AddRange(combined.Select(app => new ApplicationPackageRow(app)));
            QueuedApps.Clear();
            RebuildAvailable();

            Status = $"Loaded {combined.Count} application(s)";
            session.AppendLog(Status);
            OnPropertyChanged(nameof(QueueCountText));
        }
        catch (Exception ex)
        {
            Status = "Failed to load applications";
            session.AppendLog(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void MoveToQueue(IList? selected)
    {
        if (selected is null)
        {
            return;
        }

        // Snapshot first: moving mutates AvailableApps, which is the live selection source.
        foreach (var row in selected.Cast<ApplicationPackageRow>().ToList())
        {
            if (!QueuedApps.Contains(row))
            {
                QueuedApps.Add(row);
            }

            AvailableApps.Remove(row);
        }

        OnPropertyChanged(nameof(QueueCountText));
    }

    [RelayCommand]
    private void MoveToAvailable(IList? selected)
    {
        if (selected is null)
        {
            return;
        }

        foreach (var row in selected.Cast<ApplicationPackageRow>().ToList())
        {
            QueuedApps.Remove(row);
        }

        RebuildAvailable();
        OnPropertyChanged(nameof(QueueCountText));
    }

    [RelayCommand]
    private void QueueUpdatesFromList()
    {
        var names = AppUpdateListParser.ParseFriendlyNames(PastedUpdateList);
        if (names.Count == 0)
        {
            Status = "No 'Update available' rows found in the pasted text";
            session.AppendLog(Status);
            return;
        }

        if (allApps.Count == 0)
        {
            Status = "Load apps first (Refresh), then queue from the list";
            session.AppendLog(Status);
            return;
        }

        // Match pasted friendly names against loaded apps by friendly name or unique name.
        var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        var matched = 0;
        foreach (var row in allApps.ToList())
        {
            if (QueuedApps.Contains(row))
            {
                continue;
            }

            if (wanted.Contains(row.FriendlyName) || wanted.Contains(row.UniqueName))
            {
                QueuedApps.Add(row);
                AvailableApps.Remove(row);
                matched++;
            }
        }

        var notFound = names
            .Where(name => !allApps.Any(row =>
                string.Equals(row.FriendlyName, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(row.UniqueName, name, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Status = $"Queued {matched} of {names.Count} update(s)" + (notFound.Count > 0 ? $"; {notFound.Count} not found" : "");
        session.AppendLog(Status);
        if (notFound.Count > 0)
        {
            session.AppendLog("Not matched (refresh first, or name differs): " + string.Join(", ", notFound));
        }

        OnPropertyChanged(nameof(QueueCountText));
    }

    private void RebuildAvailable()
    {
        AvailableApps.Clear();
        foreach (var row in allApps)
        {
            if (QueuedApps.Contains(row) || !MatchesFilter(row))
            {
                continue;
            }

            AvailableApps.Add(row);
        }
    }

    private bool MatchesFilter(ApplicationPackageRow row) =>
        string.Equals(SelectedInstallState, "All", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(row.InstallState, SelectedInstallState, StringComparison.OrdinalIgnoreCase);

    [RelayCommand]
    private async Task InstallSelectedAsync()
    {
        if (session.SelectedEnvironment is null)
        {
            Status = "Select an environment first";
            session.AppendLog(Status);
            return;
        }

        if (QueuedApps.Count == 0)
        {
            Status = "Queue at least one application";
            session.AppendLog(Status);
            return;
        }

        // Install order follows the queue order exactly.
        var ordered = QueuedApps.Select(row => row.Package).ToArray();

        SetBusy("Installing/updating queued applications");
        installCts = new CancellationTokenSource();
        CancelInstallCommand.NotifyCanExecuteChanged();
        var started = DateTimeOffset.UtcNow;
        var succeeded = false;
        var summary = "";

        try
        {
            session.AppendLog($"Starting app queue for {session.SelectedEnvironment.EnvironmentId}: {ordered.Length} item(s) in order");
            var plan = new ApplicationInstallPlan(session.SelectedEnvironment.EnvironmentId, ordered);

            // Created on the UI thread so streamed pac lines marshal back to the UI for the live log.
            var progress = new Progress<string>(line => session.AppendLog(line));
            await applicationService.InstallOrUpdateAsync(plan, installCts.Token, progress);
            succeeded = true;
            summary = $"Installed/updated {ordered.Length} application(s)";
            Status = summary;
            session.AppendLog(summary);
        }
        catch (OperationCanceledException)
        {
            summary = "App install/update cancelled";
            Status = summary;
            session.AppendLog(summary);
        }
        catch (Exception ex)
        {
            summary = ex.Message;
            Status = "App install/update failed";
            session.AppendLog(ex.Message);
        }
        finally
        {
            installCts.Dispose();
            installCts = null;
            CancelInstallCommand.NotifyCanExecuteChanged();
            await historyStore.AppendAsync(new RunRecord(
                Guid.NewGuid(),
                "apps.install-or-update",
                session.SelectedEnvironment.EnvironmentId,
                started,
                DateTimeOffset.UtcNow,
                succeeded,
                summary,
                ""),
                CancellationToken.None);
            IsBusy = false;
        }
    }

    private CancellationTokenSource? installCts;

    [RelayCommand(CanExecute = nameof(CanCancelInstall))]
    private void CancelInstall() => installCts?.Cancel();

    private bool CanCancelInstall() => installCts is not null;
}

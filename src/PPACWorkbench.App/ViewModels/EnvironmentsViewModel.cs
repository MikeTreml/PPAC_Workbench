using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.EnvironmentInventory;
using PPACWorkbench.Core.Reports;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class EnvironmentsViewModel : ViewModelBase
{
    private readonly EnvironmentService environmentService;
    private readonly EnvironmentStateService stateService;
    private readonly EnvironmentAnnotationStore annotationStore;
    private readonly CsvReportService reportService;
    private readonly WorkbenchSession session;

    private Dictionary<string, EnvironmentAnnotation> annotations = new(StringComparer.OrdinalIgnoreCase);
    private bool syncingSelection;
    private bool persisting;
    private bool persistQueued;

    public EnvironmentsViewModel(
        EnvironmentService environmentService,
        EnvironmentStateService stateService,
        EnvironmentAnnotationStore annotationStore,
        CsvReportService reportService,
        WorkbenchSession session)
    {
        this.environmentService = environmentService;
        this.stateService = stateService;
        this.annotationStore = annotationStore;
        this.reportService = reportService;
        this.session = session;

        session.Environments.CollectionChanged += OnEnvironmentsChanged;
        session.PropertyChanged += OnSessionPropertyChanged;
    }

    public WorkbenchSession Session => session;

    public ObservableCollection<EnvironmentRow> Rows { get; } = [];

    [ObservableProperty]
    private EnvironmentRow? selectedRow;

    partial void OnSelectedRowChanged(EnvironmentRow? value)
    {
        if (!syncingSelection)
        {
            session.SelectedEnvironment = value?.Record;
        }
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WorkbenchSession.SelectedEnvironment))
        {
            return;
        }

        syncingSelection = true;
        SelectedRow = Rows.FirstOrDefault(row => row.EnvironmentId == session.SelectedEnvironment?.EnvironmentId);
        syncingSelection = false;
    }

    private void OnEnvironmentsChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildRows();

    private void RebuildRows()
    {
        foreach (var existing in Rows)
        {
            existing.PropertyChanged -= OnRowChanged;
        }

        Rows.Clear();
        foreach (var environment in session.Environments)
        {
            annotations.TryGetValue(environment.EnvironmentId, out var annotation);
            var row = new EnvironmentRow(environment, annotation);
            row.PropertyChanged += OnRowChanged;
            Rows.Add(row);
        }

        syncingSelection = true;
        SelectedRow = Rows.FirstOrDefault(row => row.EnvironmentId == session.SelectedEnvironment?.EnvironmentId);
        syncingSelection = false;
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        SetBusy("Loading environments");
        try
        {
            annotations = await annotationStore.LoadAsync(CancellationToken.None);
            var count = await session.RefreshEnvironmentsAsync(environmentService, CancellationToken.None);
            Status = $"Loaded {count} environments";
        }
        catch (Exception ex)
        {
            Status = "Failed to load environments";
            session.AppendLog(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CheckStatesAsync()
    {
        if (Rows.Count == 0)
        {
            Status = "Load environments first";
            return;
        }

        SetBusy("Checking provisioning states");
        try
        {
            session.AppendLog("> Get-AdminPowerAppEnvironment (provisioning state)");
            var states = await stateService.GetStatesAsync(
                new Progress<string>(session.AppendLog),
                CancellationToken.None);

            var matched = 0;
            foreach (var row in Rows)
            {
                if (states.TryGetValue(row.EnvironmentId, out var state))
                {
                    row.State = state;
                    matched++;
                }
            }

            Status = $"Provisioning state loaded for {matched} of {Rows.Count} environments";
            session.AppendLog(Status);
        }
        catch (Exception ex)
        {
            Status = "Provisioning state check failed";
            session.AppendLog(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Auto-save when an editable field (F&O URL / Note / Assigned User) changes; State updates from
    // Check States must not trigger a save.
    private async void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EnvironmentRow.FinOpsUrl)
            or nameof(EnvironmentRow.Note)
            or nameof(EnvironmentRow.AssignedUser))
        {
            await PersistAnnotationsAsync();
        }
    }

    /// <summary>
    /// Merges the rows' annotations over the stored set (so annotations for environments not
    /// currently loaded survive) and writes the file. Serialized via a guard + queued flag so
    /// overlapping edits never race on the file.
    /// </summary>
    private async Task PersistAnnotationsAsync()
    {
        if (persisting)
        {
            persistQueued = true;
            return;
        }

        persisting = true;
        try
        {
            do
            {
                persistQueued = false;
                var stored = await annotationStore.LoadAsync(CancellationToken.None);
                foreach (var row in Rows)
                {
                    var annotation = row.ToAnnotation();
                    if (annotation.IsEmpty)
                    {
                        stored.Remove(row.EnvironmentId);
                    }
                    else
                    {
                        stored[row.EnvironmentId] = annotation;
                    }
                }

                await annotationStore.SaveAsync(stored, CancellationToken.None);
                annotations = stored;
                Status = $"Saved ({DateTime.Now:HH:mm:ss})";
            }
            while (persistQueued);
        }
        catch (Exception ex)
        {
            Status = "Saving notes failed";
            session.AppendLog(ex.Message);
        }
        finally
        {
            persisting = false;
        }
    }

    [RelayCommand]
    private void ExportMarkdown()
    {
        if (Rows.Count == 0)
        {
            Status = "Load environments first";
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "Markdown files (*.md)|*.md",
            FileName = $"environments-{DateTime.Now:yyyyMMdd-HHmm}.md",
            Title = "Export Environments"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var exportRows = Rows.Select(row => new EnvironmentExportRow(
                row.DisplayName,
                row.EnvironmentId,
                row.DataverseUrl,
                row.FinOpsUrl,
                row.Type,
                row.State,
                row.Note,
                row.AssignedUser)).ToArray();

            File.WriteAllText(dialog.FileName, reportService.WriteEnvironmentsMarkdown(exportRows));
            Status = $"Exported {Rows.Count} environments to {dialog.FileName}";
            session.AppendLog(Status);
        }
        catch (Exception ex)
        {
            Status = "Environment export failed";
            session.AppendLog(ex.Message);
        }
    }
}

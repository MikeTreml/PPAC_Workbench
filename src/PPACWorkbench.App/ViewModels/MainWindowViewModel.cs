using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.Actions;
using PPACWorkbench.Core.Auth;
using PPACWorkbench.Core.Applications;
using PPACWorkbench.Core.Catalog;
using PPACWorkbench.Core.Data;
using PPACWorkbench.Core.EnvironmentInventory;
using PPACWorkbench.Core.FinOps;
using PPACWorkbench.Core.Governance;
using PPACWorkbench.Core.Lookup;
using PPACWorkbench.Core.Packages;
using PPACWorkbench.Core.PowerPages;
using PPACWorkbench.Core.Reports;
using PPACWorkbench.Core.Runners;
using PPACWorkbench.Core.RunHistory;
using PPACWorkbench.Core.Settings;
using PPACWorkbench.Core.Solutions;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly WorkbenchSession session;
    private readonly EnvironmentService environmentService;

    [ObservableProperty]
    private NavigationItem? selectedSection;

    [ObservableProperty]
    private object? currentViewModel;

    public MainWindowViewModel()
    {
        session = new WorkbenchSession();
        session.PropertyChanged += SessionOnPropertyChanged;

        var runner = new PacCliRunner();
        environmentService = new EnvironmentService(runner);
        var historyPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PPACWorkbench",
            "run-history.jsonl");
        var historyStore = new RunHistoryStore(historyPath);
        var settingsStore = SettingsStore.CreateDefault();

        var powerShellRunner = new PowerShellRunner();
        var authViewModel = new AuthViewModel(runner, session, historyStore, new PacAuthProfileService(runner), environmentService);
        var unifiedPackagesViewModel = new UnifiedPackagesViewModel(new UnifiedPackageService(runner), new DeployPreflightService(runner), session, historyStore);
        var finOpsToolsViewModel = new FinOpsToolsViewModel(new NuGetFeedService(runner), new UnifiedDevEnvironmentService(powerShellRunner), new DevBoxBootstrapService(runner), session, historyStore);
        var settingsViewModel = new SettingsViewModel(settingsStore);

        // Persisted settings are these pages' defaults: applied on startup load and on every save.
        settingsViewModel.SettingsChanged += unifiedPackagesViewModel.ApplySettings;
        settingsViewModel.SettingsChanged += finOpsToolsViewModel.ApplySettings;

        Sections =
        [
            new NavigationItem("Auth", authViewModel),
            new NavigationItem("Environments", new EnvironmentsViewModel(environmentService, new EnvironmentStateService(powerShellRunner), EnvironmentAnnotationStore.CreateDefault(), new CsvReportService(), session)),
            new NavigationItem("Environment Ops", new EnvironmentOpsViewModel(new EnvironmentLifecycleService(runner), session, historyStore)),
            new NavigationItem("Apps", new AppsViewModel(new ApplicationService(runner), session, historyStore)),
            new NavigationItem("Solutions", new SolutionsViewModel(new SolutionService(runner), session, historyStore)),
            new NavigationItem("Unified Packages", unifiedPackagesViewModel),
            new NavigationItem("Data", new DataViewModel(new DataMigrationService(runner), session, historyStore)),
            new NavigationItem("Power Pages", new PowerPagesViewModel(new PowerPagesService(runner), session, historyStore)),
            new NavigationItem("Catalog", new CatalogViewModel(new CatalogService(runner), session, historyStore)),
            new NavigationItem("Governance", new GovernanceViewModel(new GovernanceService(new PowerShellRunner()), new OrgSettingsService(runner), session, historyStore)),
            new NavigationItem("GUID Lookup", new GuidLookupViewModel(new GuidLookupService(runner), session, historyStore)),
            new NavigationItem("F&O Tools", finOpsToolsViewModel),
            new NavigationItem("Reports", new ReportsViewModel(environmentService, new ApplicationService(runner), new CsvReportService(), session, historyStore)),
            new NavigationItem("Run History", new RunHistoryViewModel(historyStore)),
            new NavigationItem("Settings", settingsViewModel)
        ];

        SelectedSection = Sections[0];
        CurrentViewModel = SelectedSection.ViewModel;
        Actions = new ActionRegistry().All.OrderBy(action => action.DisplayName).ToArray();

        // Load auth profiles and persisted settings on open so pages populate automatically.
        _ = authViewModel.RefreshAuthStatusCommand.ExecuteAsync(null);
        _ = settingsViewModel.LoadCommand.ExecuteAsync(null);
    }

    public ObservableCollection<NavigationItem> Sections { get; }

    public IReadOnlyCollection<ActionDefinition> Actions { get; }

    public WorkbenchSession Session => session;

    [ObservableProperty]
    private bool isLoadingEnvironments;

    public string HeaderText => Session.SelectedEnvironment is null
        ? "PPAC Workbench - no environment selected"
        : $"PPAC Workbench - {Session.SelectedEnvironment.Label}";

    /// <summary>
    /// Loads the environment list for the always-visible header picker, so the active environment
    /// can be chosen from any page without first visiting the Environments section.
    /// </summary>
    [RelayCommand]
    private async Task RefreshEnvironmentsAsync()
    {
        if (IsLoadingEnvironments)
        {
            return;
        }

        IsLoadingEnvironments = true;
        try
        {
            await session.RefreshEnvironmentsAsync(environmentService, CancellationToken.None);
        }
        catch (Exception ex)
        {
            session.AppendLog(ex.Message);
        }
        finally
        {
            IsLoadingEnvironments = false;
        }
    }

    partial void OnSelectedSectionChanged(NavigationItem? value)
    {
        CurrentViewModel = value?.ViewModel;
    }

    private void SessionOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkbenchSession.SelectedEnvironment))
        {
            OnPropertyChanged(nameof(HeaderText));
        }
    }
}

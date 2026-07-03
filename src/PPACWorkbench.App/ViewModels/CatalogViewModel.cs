using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.Catalog;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class CatalogViewModel(
    CatalogService catalogService,
    WorkbenchSession session,
    RunHistoryStore historyStore) : OperationViewModel(session, historyStore)
{
    // Install
    [ObservableProperty]
    private string catalogItemId = "";

    [ObservableProperty]
    private string targetEnvironment = "";

    [ObservableProperty]
    private string targetVersion = "";

    [ObservableProperty]
    private bool pollStatus = true;

    // Status
    [ObservableProperty]
    private string trackingId = "";

    [ObservableProperty]
    private string requestType = "Install";

    public IReadOnlyList<string> RequestTypes { get; } = ["Install", "Submit"];

    // Submit
    [ObservableProperty]
    private string submissionPath = "";

    [ObservableProperty]
    private string packageZipPath = "";

    [ObservableProperty]
    private string solutionZipPath = "";

    [RelayCommand]
    private async Task ListAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        Log($"> pac catalog list --environment {environment}");
        await RunOperationAsync("catalog.list", "Listing catalog items", async ct =>
        {
            await catalogService.ListAsync(environment, CreateLogProgress(), ct);
            return "Catalog items listed - see log";
        });
    }

    [RelayCommand]
    private async Task InstallAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(CatalogItemId))
        {
            Status = "Enter the catalog item id";
            return;
        }

        Log($"> pac catalog install --environment {environment} --catalog-item-id {CatalogItemId}");
        await RunOperationAsync("catalog.install", "Installing catalog item", async ct =>
        {
            await catalogService.InstallAsync(
                new CatalogInstallOptions(
                    environment,
                    CatalogItemId,
                    string.IsNullOrWhiteSpace(TargetEnvironment) ? null : TargetEnvironment,
                    string.IsNullOrWhiteSpace(TargetVersion) ? null : TargetVersion,
                    PollStatus),
                CreateLogProgress(), ct);
            return $"Catalog item {CatalogItemId} install requested";
        });
    }

    [RelayCommand]
    private async Task StatusAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(TrackingId))
        {
            Status = "Enter the request tracking id";
            return;
        }

        Log($"> pac catalog status --environment {environment} --tracking-id {TrackingId} --type {RequestType}");
        await RunOperationAsync("catalog.status", "Checking catalog request status", async ct =>
        {
            await catalogService.StatusAsync(environment, TrackingId, RequestType, CreateLogProgress(), ct);
            return $"Status retrieved for {TrackingId} - see log";
        });
    }

    [RelayCommand]
    private async Task SubmitAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(SubmissionPath))
        {
            Status = "Select the catalog submission document";
            return;
        }

        Log($"> pac catalog submit --environment {environment} --path {SubmissionPath}");
        await RunOperationAsync("catalog.submit", "Submitting catalog approval request", async ct =>
        {
            await catalogService.SubmitAsync(
                new CatalogSubmitOptions(
                    environment,
                    SubmissionPath,
                    string.IsNullOrWhiteSpace(PackageZipPath) ? null : PackageZipPath,
                    string.IsNullOrWhiteSpace(SolutionZipPath) ? null : SolutionZipPath,
                    PollStatus),
                CreateLogProgress(), ct);
            return "Catalog submission requested";
        });
    }

    [RelayCommand]
    private void BrowseSubmission() => BrowseInto("Submission (*.json)|*.json|All files (*.*)|*.*", p => SubmissionPath = p);

    [RelayCommand]
    private void BrowsePackageZip() => BrowseInto("Package ZIP (*.zip)|*.zip", p => PackageZipPath = p);

    [RelayCommand]
    private void BrowseSolutionZip() => BrowseInto("Solution ZIP (*.zip)|*.zip", p => SolutionZipPath = p);

    private static void BrowseInto(string filter, Action<string> assign)
    {
        var dialog = new OpenFileDialog { Filter = filter };
        if (dialog.ShowDialog() == true)
        {
            assign(dialog.FileName);
        }
    }
}

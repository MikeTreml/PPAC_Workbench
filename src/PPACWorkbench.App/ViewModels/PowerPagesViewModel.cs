using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.PowerPages;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class PowerPagesViewModel(
    PowerPagesService pagesService,
    WorkbenchSession session,
    RunHistoryStore historyStore) : OperationViewModel(session, historyStore)
{
    [ObservableProperty]
    private string webSiteId = "";

    [ObservableProperty]
    private string modelVersion = "Standard";

    public IReadOnlyList<string> ModelVersions { get; } = ["Standard", "Enhanced"];

    // Website content
    [ObservableProperty]
    private string downloadPath = @"C:\Temp\PowerPages";

    [ObservableProperty]
    private bool overwriteDownload = true;

    [ObservableProperty]
    private string uploadPath = "";

    [ObservableProperty]
    private string deploymentProfile = "";

    [ObservableProperty]
    private bool forceUploadAll;

    // Code site
    [ObservableProperty]
    private string codeSiteDownloadPath = @"C:\Temp\PowerPagesCode";

    [ObservableProperty]
    private string codeSiteRootPath = "";

    [ObservableProperty]
    private string codeSiteCompiledPath = "";

    [ObservableProperty]
    private string codeSiteName = "";

    [RelayCommand]
    private async Task ListSitesAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        Log($"> pac pages list --environment {environment}");
        await RunOperationAsync("pages.list", "Listing Power Pages websites", async ct =>
        {
            await pagesService.ListAsync(environment, CreateLogProgress(), ct);
            return "Websites listed - copy the website id from the log";
        });
    }

    [RelayCommand]
    private async Task DownloadAsync()
    {
        if (RequireEnvironment() is not { } environment || !RequireWebsiteId())
        {
            return;
        }

        Log($"> pac pages download --environment {environment} --path {DownloadPath} --webSiteId {WebSiteId} --modelVersion {ModelVersion}");
        await RunOperationAsync("pages.download", "Downloading website content", async ct =>
        {
            await pagesService.DownloadAsync(
                new PagesDownloadOptions(environment, DownloadPath, WebSiteId, OverwriteDownload, ModelVersion),
                CreateLogProgress(), ct);
            return $"Website downloaded to {DownloadPath}";
        }, DownloadPath);
    }

    [RelayCommand]
    private async Task UploadAsync()
    {
        if (RequireEnvironment() is not { } environment)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(UploadPath))
        {
            Status = "Select the website content folder to upload";
            return;
        }

        Log($"> pac pages upload --environment {environment} --path {UploadPath} --modelVersion {ModelVersion}");
        await RunOperationAsync("pages.upload", "Uploading website content", async ct =>
        {
            await pagesService.UploadAsync(
                new PagesUploadOptions(
                    environment,
                    UploadPath,
                    string.IsNullOrWhiteSpace(DeploymentProfile) ? null : DeploymentProfile,
                    ForceUploadAll,
                    ModelVersion),
                CreateLogProgress(), ct);
            return $"Website uploaded from {UploadPath}";
        });
    }

    [RelayCommand]
    private async Task DownloadCodeSiteAsync()
    {
        if (RequireEnvironment() is not { } environment || !RequireWebsiteId())
        {
            return;
        }

        Log($"> pac pages download-code-site --environment {environment} --path {CodeSiteDownloadPath} --webSiteId {WebSiteId}");
        await RunOperationAsync("pages.download-code-site", "Downloading code site", async ct =>
        {
            await pagesService.DownloadCodeSiteAsync(
                environment, CodeSiteDownloadPath, WebSiteId, OverwriteDownload, CreateLogProgress(), ct);
            return $"Code site downloaded to {CodeSiteDownloadPath}";
        }, CodeSiteDownloadPath);
    }

    [RelayCommand]
    private async Task UploadCodeSiteAsync()
    {
        if (string.IsNullOrWhiteSpace(CodeSiteRootPath))
        {
            Status = "Select the code site root folder";
            return;
        }

        Log($"> pac pages upload-code-site --rootPath {CodeSiteRootPath}");
        await RunOperationAsync("pages.upload-code-site", "Uploading code site", async ct =>
        {
            await pagesService.UploadCodeSiteAsync(
                new CodeSiteUploadOptions(
                    CodeSiteRootPath,
                    string.IsNullOrWhiteSpace(CodeSiteCompiledPath) ? null : CodeSiteCompiledPath,
                    string.IsNullOrWhiteSpace(CodeSiteName) ? null : CodeSiteName),
                CreateLogProgress(), ct);
            return $"Code site uploaded from {CodeSiteRootPath}";
        });
    }

    [RelayCommand]
    private void BrowseUploadPath() => BrowseFolderInto(path => UploadPath = path);

    [RelayCommand]
    private void BrowseCodeSiteRoot() => BrowseFolderInto(path => CodeSiteRootPath = path);

    private bool RequireWebsiteId()
    {
        if (string.IsNullOrWhiteSpace(WebSiteId))
        {
            Status = "Enter the website id (use List Websites to find it)";
            return false;
        }

        return true;
    }

    private static void BrowseFolderInto(Action<string> assign)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog() == true)
        {
            assign(dialog.FolderName);
        }
    }
}

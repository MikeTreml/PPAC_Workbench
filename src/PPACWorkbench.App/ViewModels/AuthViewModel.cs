using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.Auth;
using PPACWorkbench.Core.EnvironmentInventory;
using PPACWorkbench.Core.Runners;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class AuthViewModel(
    ICommandRunner runner,
    WorkbenchSession session,
    RunHistoryStore historyStore,
    PacAuthProfileService profileService,
    EnvironmentService environmentService) : ViewModelBase
{
    private const string PacInstallGuideUrl =
        "https://learn.microsoft.com/en-us/power-platform/developer/howto/install-cli-msi";
    private const string PacMsiDownloadUrl = "https://aka.ms/PowerAppsCLI";

    private bool pacMissing;

    [ObservableProperty]
    private string signedInStatus = "Sign-in status unknown - choose Refresh Profiles";

    /// <summary>The PAC auth profiles shown in the selectable grid.</summary>
    public ObservableCollection<PacAuthProfile> Profiles { get; } = [];

    [ObservableProperty]
    private PacAuthProfile? selectedProfile;

    [RelayCommand]
    private async Task CheckPacAsync()
    {
        await RunPacAsync("auth.check-pac", "Checking PAC CLI", ["--version"]);
    }

    [RelayCommand(CanExecute = nameof(CanRunPacCommands))]
    private async Task WhoAmIAsync()
    {
        await RunPacAsync("auth.who-am-i", "Checking connection (pac env who)", ["env", "who"]);
    }

    [RelayCommand(CanExecute = nameof(CanRunPacCommands))]
    private async Task InstallLatestPacAsync()
    {
        await RunPacAsync("auth.install-latest-pac", "Updating PAC CLI", ["install", "latest"]);
    }

    [RelayCommand(CanExecute = nameof(CanRunPacCommands))]
    private async Task SignInAsync()
    {
        SetBusy("Opening sign-in window (pac auth create)");
        var started = DateTimeOffset.UtcNow;
        var succeeded = false;
        var summary = "";

        try
        {
            session.AppendLog("> pac auth create  (interactive sign-in - complete it in the window/browser)");
            var result = await runner.RunInteractiveAsync(["auth", "create"], CancellationToken.None);
            succeeded = result.Succeeded;
            if (!string.IsNullOrWhiteSpace(result.StandardError))
            {
                session.AppendLog(result.StandardError.Trim());
            }

            summary = succeeded ? "Signed in" : $"Sign-in exited with code {result.ExitCode}";
            Status = summary;
            session.AppendLog(summary);
            await RefreshAuthStatusAsync();
        }
        catch (Exception ex)
        {
            summary = ex.Message;
            session.AppendLog(ex.Message);
            Status = "Sign-in failed";
        }
        finally
        {
            await historyStore.AppendAsync(new RunRecord(
                Guid.NewGuid(),
                "auth.sign-in",
                session.SelectedEnvironment?.EnvironmentId ?? "",
                started,
                DateTimeOffset.UtcNow,
                succeeded,
                summary,
                ""),
                CancellationToken.None);
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunPacCommands))]
    private async Task SignOutAsync()
    {
        if (SelectedProfile is null)
        {
            Status = "Select a profile to sign out";
            session.AppendLog(Status);
            return;
        }

        await RunPacAsync(
            "auth.sign-out",
            $"Removing auth profile [{SelectedProfile.Index}]",
            ["auth", "delete", "--index", SelectedProfile.Index.ToString()]);
        await RefreshAuthStatusAsync();
    }

    // Always executable: this is the natural retry after installing PAC or a transient failure.
    [RelayCommand]
    private async Task RefreshAuthStatusAsync()
    {
        SetBusy("Loading auth profiles");
        try
        {
            var profiles = await profileService.ListAsync(CancellationToken.None);
            Profiles.Clear();
            foreach (var profile in profiles)
            {
                Profiles.Add(profile);
            }

            SelectedProfile = Profiles.FirstOrDefault(profile => profile.IsActive) ?? Profiles.FirstOrDefault();
            UpdateSignedInStatus();
            Status = $"Loaded {Profiles.Count} auth profile(s)";
            pacMissing = false;
            NotifyPacCommandCanExecuteChanged();
        }
        catch (PacCliNotFoundException ex)
        {
            pacMissing = true;
            NotifyPacCommandCanExecuteChanged();
            SignedInStatus = "Power Platform CLI is not installed or not on PATH";
            session.AppendLog(ex.Message);
        }
        catch (Exception ex)
        {
            SignedInStatus = "Failed to load auth profiles - see log";
            Status = "Failed to load auth profiles";
            session.AppendLog(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRunPacCommands))]
    private async Task UseSelectedProfileAsync()
    {
        if (SelectedProfile is null)
        {
            Status = "Select a profile first";
            session.AppendLog(Status);
            return;
        }

        SetBusy($"Selecting auth profile [{SelectedProfile.Index}]");
        try
        {
            session.AppendLog($"> pac auth select --index {SelectedProfile.Index}");
            await profileService.SelectAsync(SelectedProfile.Index, CancellationToken.None);
            Status = $"Active profile set to {SelectedProfile.Display}";
            session.AppendLog(Status);

            // The active org may change with the profile, so reload profiles and environments.
            await RefreshAuthStatusAsync();
            await session.RefreshEnvironmentsAsync(environmentService, CancellationToken.None);
        }
        catch (Exception ex)
        {
            Status = "Failed to select profile";
            session.AppendLog(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void UpdateSignedInStatus()
    {
        var active = Profiles.FirstOrDefault(profile => profile.IsActive);
        SignedInStatus = active is null
            ? "Not signed in"
            : $"Signed in as {active.Display}{(active.EnvironmentUrl is null ? "" : $"  ->  {active.EnvironmentUrl}")}";
    }

    [RelayCommand]
    private void OpenPacInstallGuide()
    {
        Process.Start(new ProcessStartInfo(PacInstallGuideUrl) { UseShellExecute = true });
    }

    [RelayCommand]
    private async Task InstallPacMsiAsync()
    {
        SetBusy("Downloading PAC MSI");
        var started = DateTimeOffset.UtcNow;
        var succeeded = false;
        var summary = "";
        var downloadPath = Path.Combine(Path.GetTempPath(), "powerapps-cli-1.0.msi");

        try
        {
            session.AppendLog($"Downloading PAC MSI from {PacMsiDownloadUrl}");
            using var client = new HttpClient();
            using var response = await client.GetAsync(
                PacMsiDownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                CancellationToken.None);
            response.EnsureSuccessStatusCode();

            await using (var input = await response.Content.ReadAsStreamAsync(CancellationToken.None))
            await using (var output = File.Create(downloadPath))
            {
                await input.CopyToAsync(output, CancellationToken.None);
            }

            EnsureSignedByMicrosoft(downloadPath);

            session.AppendLog($"Starting installer: {downloadPath}");
            Process.Start(new ProcessStartInfo(downloadPath) { UseShellExecute = true });

            succeeded = true;
            summary = "PAC MSI installer started. Finish the installer, then restart PPAC Workbench.";
            Status = summary;
            session.AppendLog(summary);
        }
        catch (Exception ex)
        {
            summary = ex.Message;
            Status = "PAC MSI install start failed";
            session.AppendLog(ex.Message);
        }
        finally
        {
            await historyStore.AppendAsync(new RunRecord(
                Guid.NewGuid(),
                "auth.install-pac-msi",
                session.SelectedEnvironment?.EnvironmentId ?? "",
                started,
                DateTimeOffset.UtcNow,
                succeeded,
                summary,
                downloadPath),
                CancellationToken.None);
            IsBusy = false;
        }
    }

    private async Task RunPacAsync(string actionId, string busyText, IReadOnlyList<string> arguments)
    {
        SetBusy(busyText);
        var started = DateTimeOffset.UtcNow;
        var succeeded = false;
        var summary = busyText;

        try
        {
            session.AppendLog($"> pac {string.Join(" ", arguments)}");
            var result = await runner.RunAsync("pac", arguments, null, CancellationToken.None);
            if (!string.IsNullOrWhiteSpace(result.StandardOutput))
            {
                session.AppendLog(result.StandardOutput.Trim());
            }

            if (!string.IsNullOrWhiteSpace(result.StandardError))
            {
                session.AppendLog(result.StandardError.Trim());
            }

            // pac can exit 0 while printing "Error: ..." (e.g. no auth profile), so judge success
            // by IndicatesFailure, not the exit code alone.
            succeeded = !result.IndicatesFailure;
            if (result.ExitCode == -1 && result.StandardError.Contains("Power Platform CLI", StringComparison.OrdinalIgnoreCase))
            {
                pacMissing = true;
                NotifyPacCommandCanExecuteChanged();
                summary = "Power Platform CLI is not installed or not on PATH";
                Status = summary;
            }
            else
            {
                pacMissing = false;
                NotifyPacCommandCanExecuteChanged();
                summary = succeeded
                    ? $"{busyText} completed"
                    : $"{busyText} failed: {result.FailureMessage}";
                Status = succeeded ? $"{busyText} completed" : $"{busyText} failed";
            }
        }
        catch (Exception ex)
        {
            summary = ex.Message;
            session.AppendLog(ex.Message);
            Status = "Failed";
        }
        finally
        {
            await historyStore.AppendAsync(new RunRecord(
                Guid.NewGuid(),
                actionId,
                session.SelectedEnvironment?.EnvironmentId ?? "",
                started,
                DateTimeOffset.UtcNow,
                succeeded,
                summary,
                ""),
                CancellationToken.None);
            IsBusy = false;
        }
    }

    private bool CanRunPacCommands() => !pacMissing;

    private void NotifyPacCommandCanExecuteChanged()
    {
        InstallLatestPacCommand.NotifyCanExecuteChanged();
        SignInCommand.NotifyCanExecuteChanged();
        SignOutCommand.NotifyCanExecuteChanged();
        UseSelectedProfileCommand.NotifyCanExecuteChanged();
        WhoAmICommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Signer check only (embedded certificate subject + chain) - not a full WinVerifyTrust
    /// file-hash validation, but enough to reject an unsigned or non-Microsoft download.
    /// </summary>
    private static void EnsureSignedByMicrosoft(string filePath)
    {
        X509Certificate2 certificate;
        try
        {
            certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(filePath));
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException(
                "Downloaded MSI is not Authenticode-signed; refusing to launch it. Download it manually from https://aka.ms/PowerAppsCLI.");
        }

        using (certificate)
        {
            if (!certificate.Subject.Contains("O=Microsoft Corporation", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Downloaded MSI is not signed by Microsoft (signer: {certificate.Subject}); refusing to launch it.");
            }

            using var chain = new X509Chain();
            if (!chain.Build(certificate))
            {
                throw new InvalidOperationException(
                    "Downloaded MSI signer certificate chain could not be validated; refusing to launch it.");
            }
        }
    }
}

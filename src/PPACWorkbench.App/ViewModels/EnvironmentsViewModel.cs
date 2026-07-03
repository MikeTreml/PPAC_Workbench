using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.EnvironmentInventory;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class EnvironmentsViewModel(
    EnvironmentService environmentService,
    WorkbenchSession session) : ViewModelBase
{
    public WorkbenchSession Session => session;

    public ObservableCollection<EnvironmentRecord> Environments => session.Environments;

    [RelayCommand]
    private async Task RefreshAsync()
    {
        SetBusy("Loading environments");
        try
        {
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
}

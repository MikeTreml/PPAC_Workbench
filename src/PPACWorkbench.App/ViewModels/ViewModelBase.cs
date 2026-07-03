using CommunityToolkit.Mvvm.ComponentModel;

namespace PPACWorkbench.App.ViewModels;

public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string status = "Ready";

    protected void SetBusy(string status)
    {
        IsBusy = true;
        Status = status;
    }

    protected void ClearBusy(string status = "Ready")
    {
        IsBusy = false;
        Status = status;
    }
}

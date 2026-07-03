using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class RunHistoryViewModel(RunHistoryStore historyStore) : ViewModelBase
{
    public ObservableCollection<RunRecord> Runs { get; } = [];

    [RelayCommand]
    private async Task RefreshAsync()
    {
        SetBusy("Loading run history");
        try
        {
            var rows = await historyStore.ReadAsync(CancellationToken.None);
            Runs.Clear();
            foreach (var row in rows)
            {
                Runs.Add(row);
            }

            Status = $"Loaded {Runs.Count} runs";
        }
        catch (Exception ex)
        {
            Status = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}

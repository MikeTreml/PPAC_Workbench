using CommunityToolkit.Mvvm.Input;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.EnvironmentInventory;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.App.ViewModels;

/// <summary>
/// Base for pages whose commands run pac-backed operations: provides the shared
/// busy/log/cancel/run-history envelope so each command only supplies the work and a summary.
/// </summary>
public abstract partial class OperationViewModel(WorkbenchSession session, RunHistoryStore historyStore) : ViewModelBase
{
    private CancellationTokenSource? operationCts;

    protected WorkbenchSession Session => session;

    protected EnvironmentRecord? SelectedEnvironment => session.SelectedEnvironment;

    protected void Log(string message) => session.AppendLog(message);

    /// <summary>Progress sink created per operation on the UI thread so streamed pac lines
    /// marshal back for the live log.</summary>
    protected IProgress<string> CreateLogProgress() => new Progress<string>(session.AppendLog);

    [RelayCommand(CanExecute = nameof(CanCancelOperation))]
    private void CancelOperation() => operationCts?.Cancel();

    private bool CanCancelOperation() => operationCts is not null;

    /// <summary>
    /// Returns the selected environment's id, or null (with a status message) when none is
    /// selected. Callers return early on null.
    /// </summary>
    protected string? RequireEnvironment()
    {
        if (session.SelectedEnvironment is null)
        {
            Status = "Select an environment first";
            session.AppendLog(Status);
            return null;
        }

        return session.SelectedEnvironment.EnvironmentId;
    }

    protected async Task RunOperationAsync(
        string actionId,
        string busyText,
        Func<CancellationToken, Task<string>> operation,
        string logPath = "")
    {
        SetBusy(busyText);
        operationCts = new CancellationTokenSource();
        CancelOperationCommand.NotifyCanExecuteChanged();
        var started = DateTimeOffset.UtcNow;
        var succeeded = false;
        var summary = "";

        try
        {
            summary = await operation(operationCts.Token);
            succeeded = true;
            Status = summary;
            session.AppendLog(summary);
        }
        catch (OperationCanceledException)
        {
            summary = $"{busyText} cancelled";
            Status = summary;
            session.AppendLog(summary);
        }
        catch (Exception ex)
        {
            summary = ex.Message;
            Status = $"{busyText} failed";
            session.AppendLog(ex.Message);
        }
        finally
        {
            operationCts.Dispose();
            operationCts = null;
            CancelOperationCommand.NotifyCanExecuteChanged();
            await historyStore.AppendAsync(new RunRecord(
                Guid.NewGuid(),
                actionId,
                session.SelectedEnvironment?.EnvironmentId ?? "",
                started,
                DateTimeOffset.UtcNow,
                succeeded,
                summary,
                logPath),
                CancellationToken.None);
            IsBusy = false;
        }
    }
}

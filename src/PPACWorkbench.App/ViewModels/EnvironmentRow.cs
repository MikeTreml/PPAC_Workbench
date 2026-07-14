using CommunityToolkit.Mvvm.ComponentModel;
using PPACWorkbench.Core.EnvironmentInventory;

namespace PPACWorkbench.App.ViewModels;

/// <summary>
/// Grid row for the Environments page: read-only inventory fields from the PAC record, the
/// live-updatable provisioning state, and the user-editable, persisted F&amp;O URL, Note, and
/// Assigned User (there is no PAC/admin call that returns the F&amp;O URL, so it is entered by hand).
/// </summary>
public sealed partial class EnvironmentRow : ObservableObject
{
    public EnvironmentRow(EnvironmentRecord record, EnvironmentAnnotation? annotation)
    {
        Record = record;
        finOpsUrl = annotation?.FinOpsUrl ?? "";
        note = annotation?.Note ?? "";
        assignedUser = annotation?.AssignedUser ?? "";
    }

    public EnvironmentRecord Record { get; }

    public string DisplayName => Record.DisplayName ?? "";

    public string EnvironmentId => Record.EnvironmentId;

    public string DataverseUrl => Record.EnvironmentUrl ?? "";

    public string Type => Record.Type ?? "";

    [ObservableProperty]
    private string state = "";

    [ObservableProperty]
    private string finOpsUrl;

    [ObservableProperty]
    private string note;

    [ObservableProperty]
    private string assignedUser;

    public EnvironmentAnnotation ToAnnotation() => new()
    {
        FinOpsUrl = FinOpsUrl.Trim(),
        Note = Note.Trim(),
        AssignedUser = AssignedUser.Trim(),
    };
}

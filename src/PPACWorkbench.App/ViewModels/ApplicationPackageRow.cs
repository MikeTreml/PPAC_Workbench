using PPACWorkbench.Core.Applications;

namespace PPACWorkbench.App.ViewModels;

public sealed class ApplicationPackageRow(ApplicationPackage package)
{
    public ApplicationPackage Package { get; } = package;

    public string FriendlyName => Package.FriendlyName ?? "";

    public string UniqueName => Package.UniqueName;

    public string InstallState => Package.InstallState;
}

namespace PPACWorkbench.Core.Applications;

public sealed record ApplicationPackage(
    string UniqueName,
    string? FriendlyName,
    string? Publisher,
    string? Version,
    string InstallState)
{
    public string Label => string.IsNullOrWhiteSpace(FriendlyName) ? UniqueName : FriendlyName;
}

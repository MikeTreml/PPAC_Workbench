namespace PPACWorkbench.Core.EnvironmentInventory;

public sealed record EnvironmentRecord(
    string EnvironmentId,
    string? DisplayName,
    string? EnvironmentUrl,
    string? Type,
    string? Region,
    string? OrganizationId = null)
{
    public string Label => string.IsNullOrWhiteSpace(DisplayName)
        ? EnvironmentId
        : $"{DisplayName} ({EnvironmentId})";
}

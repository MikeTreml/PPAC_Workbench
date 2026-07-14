namespace PPACWorkbench.Core.Reports;

/// <summary>One row of the environment Markdown export: inventory joined with live state and annotations.</summary>
public sealed record EnvironmentExportRow(
    string DisplayName,
    string EnvironmentId,
    string DataverseUrl,
    string FinOpsUrl,
    string Type,
    string State,
    string Note,
    string AssignedUser);

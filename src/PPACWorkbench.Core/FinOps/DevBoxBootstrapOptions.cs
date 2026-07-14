namespace PPACWorkbench.Core.FinOps;

/// <summary>Parameters for an unattended Bootstrap-UnifiedDev.ps1 run (interactive prompts are skipped for anything supplied).</summary>
public sealed record DevBoxBootstrapOptions(
    bool CreateNewEnvironment,
    string? DataverseUrl,
    string VisualStudioEdition,
    string AuthMethod,
    string? TemplateId,
    string? DisplayName,
    string? Location,
    string? Region,
    bool DemoData,
    int TimeoutMinutes,
    bool InstallDgml,
    bool InstallSevenZip);

namespace PPACWorkbench.Core.Runners;

/// <summary>
/// The Power Platform CLI (pac) could not be launched at all - distinct from a pac command
/// that ran and failed, so the UI can offer install guidance rather than a generic error.
/// </summary>
public sealed class PacCliNotFoundException(string message) : InvalidOperationException(message);

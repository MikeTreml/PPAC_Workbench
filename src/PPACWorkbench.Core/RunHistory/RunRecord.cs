namespace PPACWorkbench.Core.RunHistory;

public sealed record RunRecord(
    Guid Id,
    string ActionId,
    string EnvironmentId,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    bool Succeeded,
    string Summary,
    string LogPath)
{
    public TimeSpan Duration => FinishedAt - StartedAt;
}

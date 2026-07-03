namespace PPACWorkbench.Core.Auth;

/// <summary>
/// A PAC CLI authentication profile as reported by <c>pac auth list</c>.
/// </summary>
public sealed record PacAuthProfile(
    int Index,
    bool IsActive,
    string? Kind,
    string? User,
    string? EnvironmentUrl)
{
    public string Display => string.IsNullOrWhiteSpace(User) ? $"Profile {Index}" : User!;
}

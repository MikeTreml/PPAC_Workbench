namespace PPACWorkbench.Core.Auth;

public sealed record AuthProfile(
    string TenantId,
    string ClientId,
    string? ClientSecret,
    bool UseServicePrincipal,
    string[]? Scopes = null);

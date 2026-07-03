using Microsoft.Identity.Client;

namespace PPACWorkbench.Core.Auth;

public sealed class TokenProvider(AuthProfile profile)
{
    private static readonly string[] ServicePrincipalScopes = ["https://api.powerplatform.com/.default"];
    private static readonly string[] DelegatedScopes = ["https://api.powerplatform.com/user_impersonation"];

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        AuthenticationResult result;
        var scopes = profile.Scopes is { Length: > 0 }
            ? profile.Scopes
            : profile.UseServicePrincipal
                ? ServicePrincipalScopes
                : DelegatedScopes;

        if (profile.UseServicePrincipal)
        {
            if (string.IsNullOrWhiteSpace(profile.ClientSecret))
            {
                throw new InvalidOperationException("Client secret is required for service principal authentication.");
            }

            var app = ConfidentialClientApplicationBuilder
                .Create(profile.ClientId)
                .WithTenantId(profile.TenantId)
                .WithClientSecret(profile.ClientSecret)
                .Build();

            result = await app.AcquireTokenForClient(scopes).ExecuteAsync(cancellationToken);
        }
        else
        {
            var app = PublicClientApplicationBuilder
                .Create(profile.ClientId)
                .WithTenantId(profile.TenantId)
                .WithRedirectUri("https://login.microsoftonline.com/common/oauth2/nativeclient")
                .Build();

            result = await app.AcquireTokenInteractive(scopes).ExecuteAsync(cancellationToken);
        }

        return result.AccessToken;
    }
}

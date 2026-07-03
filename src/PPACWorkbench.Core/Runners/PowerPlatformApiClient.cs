using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using PPACWorkbench.Core.Auth;

namespace PPACWorkbench.Core.Runners;

public sealed class PowerPlatformApiClient(TokenProvider tokenProvider, HttpClient httpClient)
{
    private const string ApiVersion = "2022-03-01-preview";

    public Task<JsonDocument> ListApplicationPackagesAsync(
        string environmentId,
        string? installState,
        CancellationToken cancellationToken)
    {
        var path =
            $"https://api.powerplatform.com/appmanagement/environments/{Uri.EscapeDataString(environmentId)}/applicationPackages?api-version={ApiVersion}";
        if (!string.IsNullOrWhiteSpace(installState))
        {
            path += $"&appInstallState={Uri.EscapeDataString(installState)}";
        }

        return SendJsonAsync(HttpMethod.Get, path, null, cancellationToken);
    }

    public Task<JsonDocument> InstallApplicationPackageAsync(
        string environmentId,
        string uniqueName,
        CancellationToken cancellationToken)
    {
        var path =
            $"https://api.powerplatform.com/appmanagement/environments/{Uri.EscapeDataString(environmentId)}/applicationPackages/{Uri.EscapeDataString(uniqueName)}/install?api-version={ApiVersion}";
        return SendJsonAsync(HttpMethod.Post, path, "{}", cancellationToken);
    }

    public Task<JsonDocument> GetOperationAsync(
        string environmentId,
        string operationId,
        CancellationToken cancellationToken)
    {
        var path =
            $"https://api.powerplatform.com/appmanagement/environments/{Uri.EscapeDataString(environmentId)}/operations/{Uri.EscapeDataString(operationId)}?api-version={ApiVersion}";
        return SendJsonAsync(HttpMethod.Get, path, null, cancellationToken);
    }

    private async Task<JsonDocument> SendJsonAsync(
        HttpMethod method,
        string uri,
        string? body,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            await tokenProvider.GetAccessTokenAsync(cancellationToken));

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
    }
}

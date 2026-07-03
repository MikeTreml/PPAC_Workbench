using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Auth;

/// <summary>
/// Lists and selects PAC CLI auth profiles (<c>pac auth list</c> / <c>pac auth select</c>).
/// </summary>
public sealed class PacAuthProfileService(ICommandRunner runner)
{
    public async Task<IReadOnlyList<PacAuthProfile>> ListAsync(CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync("pac", ["auth", "list"], null, cancellationToken);
        if (result.IndicatesFailure)
        {
            throw result.CreateFailureException();
        }

        return Parse(result.StandardOutput);
    }

    public async Task SelectAsync(int index, CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync(
            "pac",
            ["auth", "select", "--index", index.ToString()],
            null,
            cancellationToken);

        if (result.IndicatesFailure)
        {
            throw result.CreateFailureException();
        }
    }

    public async Task DeleteAsync(int index, CancellationToken cancellationToken)
    {
        var result = await runner.RunAsync(
            "pac",
            ["auth", "delete", "--index", index.ToString()],
            null,
            cancellationToken);

        if (result.IndicatesFailure)
        {
            throw result.CreateFailureException();
        }
    }

    /// <summary>
    /// Parses the <c>pac auth list</c> table. The active profile row carries a standalone '*' marker,
    /// an index token like "[1]", a user token containing '@', and an environment URL token.
    /// </summary>
    public static IReadOnlyList<PacAuthProfile> Parse(string output)
    {
        var profiles = new List<PacAuthProfile>();
        if (string.IsNullOrWhiteSpace(output))
        {
            return profiles;
        }

        foreach (var rawLine in output.Split('\n'))
        {
            var tokens = rawLine.Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);

            var indexToken = tokens.FirstOrDefault(token => token.Length > 2 && token[0] == '[' && token[^1] == ']');
            if (indexToken is null || !int.TryParse(indexToken[1..^1], out var index))
            {
                continue;
            }

            var isActive = tokens.Contains("*");
            var user = tokens.FirstOrDefault(token => token.Contains('@'));
            var url = tokens.FirstOrDefault(token => token.StartsWith("http", StringComparison.OrdinalIgnoreCase));
            var kind = tokens.FirstOrDefault(token => token.Length > 1 && token.All(char.IsLetter) && token.All(char.IsUpper));

            profiles.Add(new PacAuthProfile(index, isActive, kind, user, url));
        }

        return profiles;
    }
}

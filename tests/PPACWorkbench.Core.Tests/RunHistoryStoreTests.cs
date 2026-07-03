using FluentAssertions;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.Core.Tests;

public sealed class RunHistoryStoreTests
{
    [Fact]
    public async Task ReadAsync_skips_corrupt_lines()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ppac_history_{Guid.NewGuid():N}.jsonl");
        var store = new RunHistoryStore(path);

        try
        {
            await store.AppendAsync(new RunRecord(
                Guid.NewGuid(), "auth.sign-in", "env-1",
                DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow, true, "ok", ""),
                CancellationToken.None);
            await File.AppendAllTextAsync(path, "{\"torn write" + Environment.NewLine);
            await store.AppendAsync(new RunRecord(
                Guid.NewGuid(), "apps.install-or-update", "env-1",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, false, "failed", ""),
                CancellationToken.None);

            var rows = await store.ReadAsync(CancellationToken.None);

            rows.Should().HaveCount(2);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

using FluentAssertions;
using PPACWorkbench.Core.EnvironmentInventory;

namespace PPACWorkbench.Core.Tests;

public sealed class EnvironmentAnnotationStoreTests
{
    [Fact]
    public async Task Round_trips_annotations_keyed_by_environment_id()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ppac-ann-{Guid.NewGuid():N}.json");
        var store = new EnvironmentAnnotationStore(path);

        try
        {
            await store.SaveAsync(new Dictionary<string, EnvironmentAnnotation>
            {
                ["env-1"] = new EnvironmentAnnotation
                {
                    Note = "prod - careful",
                    AssignedUser = "mtreml",
                    FinOpsUrl = "https://mig.operations.dynamics.com",
                },
            }, CancellationToken.None);

            var loaded = await store.LoadAsync(CancellationToken.None);

            loaded.Should().ContainKey("env-1");
            loaded["env-1"].Note.Should().Be("prod - careful");
            loaded["env-1"].AssignedUser.Should().Be("mtreml");
            loaded["env-1"].FinOpsUrl.Should().Be("https://mig.operations.dynamics.com");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task LoadAsync_returns_empty_when_file_missing()
    {
        var store = new EnvironmentAnnotationStore(
            Path.Combine(Path.GetTempPath(), $"ppac-missing-{Guid.NewGuid():N}.json"));

        (await store.LoadAsync(CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public void IsEmpty_true_only_when_both_fields_blank()
    {
        new EnvironmentAnnotation().IsEmpty.Should().BeTrue();
        new EnvironmentAnnotation { Note = "x" }.IsEmpty.Should().BeFalse();
        new EnvironmentAnnotation { AssignedUser = "y" }.IsEmpty.Should().BeFalse();
        new EnvironmentAnnotation { FinOpsUrl = "https://z.operations.dynamics.com" }.IsEmpty.Should().BeFalse();
    }
}

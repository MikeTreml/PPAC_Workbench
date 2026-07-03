using FluentAssertions;
using PPACWorkbench.Core.Actions;

namespace PPACWorkbench.Core.Tests;

public sealed class ActionRunnerTests
{
    [Fact]
    public void RenderPreview_replaces_declared_inputs()
    {
        var preview = new ActionRunner(new ActionRegistry()).RenderPreview(
            "apps.install-or-update",
            new Dictionary<string, string>
            {
                ["environmentId"] = "env-1",
                ["applicationName"] = "AppA"
            });

        preview.Should().Be("pac application install --environment env-1 --application-name AppA");
    }

    [Fact]
    public void RenderPreview_rejects_missing_inputs()
    {
        var action = () => new ActionRunner(new ActionRegistry()).RenderPreview(
            "apps.install-or-update",
            new Dictionary<string, string>());

        action.Should().Throw<InvalidOperationException>().WithMessage("*environmentId*");
    }
}

using FluentAssertions;
using PPACWorkbench.Core.Packages;

namespace PPACWorkbench.Core.Tests;

public sealed class UnifiedPackageServiceTests
{
    [Fact]
    public void PackageDeployOptions_keeps_paths_explicit()
    {
        var options = new PackageDeployOptions(
            @"C:\Temp\Test_AXDeployableRuntime.zip",
            @"C:\Temp\Uni",
            @"C:\AOSService\PackagesLocalDirectory\bin\ModelUtil.exe",
            "https://ph-exflow.crm.dynamics.com",
            CleanOutputAfterSuccess: true);

        options.ModelUtilPath.Should().EndWith("ModelUtil.exe");
        options.UnifiedOutputPath.Should().Be(@"C:\Temp\Uni");
    }
}

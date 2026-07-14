using FluentAssertions;
using PPACWorkbench.Core.Packages;
using PPACWorkbench.Core.Runners;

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

    [Fact]
    public async Task DeployPackageAsync_throws_when_dll_is_missing()
    {
        var service = new UnifiedPackageService(new FakeCommandRunner());
        var missingDll = Path.Combine(Path.GetTempPath(), $"ppac-missing-{Guid.NewGuid():N}.dll");

        var act = () => service.DeployPackageAsync(missingDll, "https://contoso.crm.dynamics.com", null, CancellationToken.None);

        await act.Should().ThrowAsync<FileNotFoundException>();
    }

    [Fact]
    public async Task DeployPackageAsync_runs_pac_package_deploy_for_selected_dll()
    {
        var runner = new FakeCommandRunner();
        var service = new UnifiedPackageService(runner);
        var dllPath = Path.Combine(Path.GetTempPath(), $"ppac-package-{Guid.NewGuid():N}.dll");
        await File.WriteAllBytesAsync(dllPath, [0]);

        try
        {
            await service.DeployPackageAsync(dllPath, "https://contoso.crm.dynamics.com", null, CancellationToken.None);
        }
        finally
        {
            File.Delete(dllPath);
        }

        runner.Calls.Should().ContainSingle();
        runner.Calls[0].FileName.Should().Be("pac");
        runner.Calls[0].Arguments.Should().Equal(
            "package", "deploy", "--logConsole", "--environment", "https://contoso.crm.dynamics.com", "--package", dllPath);
    }

    [Fact]
    public async Task DeployPackageAsync_throws_when_pac_fails()
    {
        var runner = new FakeCommandRunner(new CommandResult(
            "pac",
            [],
            1,
            "",
            "deployment failed",
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow));
        var service = new UnifiedPackageService(runner);
        var dllPath = Path.Combine(Path.GetTempPath(), $"ppac-package-{Guid.NewGuid():N}.dll");
        await File.WriteAllBytesAsync(dllPath, [0]);

        try
        {
            var act = () => service.DeployPackageAsync(dllPath, "https://contoso.crm.dynamics.com", null, CancellationToken.None);

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*deployment failed*");
        }
        finally
        {
            File.Delete(dllPath);
        }
    }

    [Fact]
    public async Task DeployPackageArchiveAsync_extracts_and_deploys_nested_template_package()
    {
        var runner = new FakeCommandRunner();
        var service = new UnifiedPackageService(runner);
        var zipPath = Path.Combine(Path.GetTempPath(), $"ppac-artifact-{Guid.NewGuid():N}.zip");
        var stagingDir = Path.Combine(Path.GetTempPath(), $"ppac-staging-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(stagingDir, "PPACDeployablePackage"));
        await File.WriteAllBytesAsync(Path.Combine(stagingDir, "PPACDeployablePackage", "TemplatePackage.dll"), [0]);
        await File.WriteAllTextAsync(Path.Combine(stagingDir, "PPACDeployablePackage", "ImportConfig.xml"), "<config/>");
        System.IO.Compression.ZipFile.CreateFromDirectory(stagingDir, zipPath);

        try
        {
            await service.DeployPackageArchiveAsync(zipPath, "https://contoso.crm.dynamics.com", null, CancellationToken.None);
        }
        finally
        {
            Directory.Delete(stagingDir, recursive: true);
            File.Delete(zipPath);
        }

        runner.Calls.Should().ContainSingle();
        runner.Calls[0].Arguments.Should().Contain("--package");
        runner.Calls[0].Arguments[^1].Should().EndWith("TemplatePackage.dll");
    }

    [Fact]
    public async Task DeployPackageArchiveAsync_throws_when_zip_has_no_template_package()
    {
        var service = new UnifiedPackageService(new FakeCommandRunner());
        var zipPath = Path.Combine(Path.GetTempPath(), $"ppac-artifact-{Guid.NewGuid():N}.zip");
        var stagingDir = Path.Combine(Path.GetTempPath(), $"ppac-staging-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDir);
        await File.WriteAllTextAsync(Path.Combine(stagingDir, "readme.txt"), "not a package");
        System.IO.Compression.ZipFile.CreateFromDirectory(stagingDir, zipPath);

        try
        {
            var act = () => service.DeployPackageArchiveAsync(zipPath, "https://contoso.crm.dynamics.com", null, CancellationToken.None);

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*TemplatePackage.dll was not found*");
        }
        finally
        {
            Directory.Delete(stagingDir, recursive: true);
            File.Delete(zipPath);
        }
    }

    [Fact]
    public async Task DeployPackageArchiveAsync_throws_when_zip_is_missing()
    {
        var service = new UnifiedPackageService(new FakeCommandRunner());

        var act = () => service.DeployPackageArchiveAsync(
            Path.Combine(Path.GetTempPath(), $"ppac-missing-{Guid.NewGuid():N}.zip"),
            "https://contoso.crm.dynamics.com",
            null,
            CancellationToken.None);

        await act.Should().ThrowAsync<FileNotFoundException>();
    }
}

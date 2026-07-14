using FluentAssertions;
using PPACWorkbench.Core.FinOps;
using PPACWorkbench.Core.Runners;

namespace PPACWorkbench.Core.Tests;

public sealed class FinOpsServiceTests
{
    [Theory]
    [InlineData(
        @"C:\Nugets\Microsoft.Dynamics.AX.Platform.CompilerPackage.7.0.7521.60.nupkg",
        "Microsoft.Dynamics.AX.Platform.CompilerPackage",
        "7.0.7521.60")]
    [InlineData(
        @"C:\Nugets\Microsoft.Dynamics.AX.Application1.DevALM.BuildXpp.10.0.2263.46.nupkg",
        "Microsoft.Dynamics.AX.Application1.DevALM.BuildXpp",
        "10.0.2263.46")]
    public void ParsePackageFileName_splits_id_and_version(string path, string expectedId, string expectedVersion)
    {
        var package = NuGetFeedService.ParsePackageFileName(path);

        package.Id.Should().Be(expectedId);
        package.Version.Should().Be(expectedVersion);
    }

    [Fact]
    public void ParsePackageFileName_without_numeric_segment_keeps_whole_name_as_id()
    {
        var package = NuGetFeedService.ParsePackageFileName(@"C:\Nugets\Some.Package.nupkg");

        package.Id.Should().Be("Some.Package");
        package.Version.Should().Be("");
    }

    [Fact]
    public async Task PushPackagesAsync_pushes_each_package_via_dotnet_with_temp_config()
    {
        var runner = new FakeCommandRunner();
        var service = new NuGetFeedService(runner);
        var packages = new[]
        {
            new NuGetPackageFile(@"C:\Nugets\A.1.0.0.nupkg", "A", "1.0.0"),
            new NuGetPackageFile(@"C:\Nugets\B.2.0.0.nupkg", "B", "2.0.0"),
        };

        await service.PushPackagesAsync(packages, "https://pkgs.dev.azure.com/org/_packaging/feed/nuget/v3/index.json", "pat-token", null, CancellationToken.None);

        runner.Calls.Should().HaveCount(2);
        runner.Calls[0].FileName.Should().Be("dotnet");
        runner.Calls[0].Arguments.Should().ContainInOrder("nuget", "push", @"C:\Nugets\A.1.0.0.nupkg", "--source", "WorkbenchPushFeed");
        runner.Calls[0].WorkingDirectory.Should().NotBeNull();
        Directory.Exists(runner.Calls[0].WorkingDirectory).Should().BeFalse("the temp nuget.config with the PAT must be cleaned up");
    }

    [Fact]
    public async Task PushPackagesAsync_throws_on_push_failure_and_still_cleans_up()
    {
        var runner = new FakeCommandRunner(new CommandResult(
            "dotnet", [], 1, "", "error: Response status code does not indicate success: 401", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        var service = new NuGetFeedService(runner);

        var act = () => service.PushPackagesAsync(
            [new NuGetPackageFile(@"C:\Nugets\A.1.0.0.nupkg", "A", "1.0.0")],
            "https://pkgs.dev.azure.com/org/_packaging/feed/nuget/v3/index.json",
            "pat-token",
            null,
            CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*401*");
        Directory.Exists(runner.Calls[0].WorkingDirectory).Should().BeFalse();
    }

    [Fact]
    public void UpdatePackagesConfig_rewrites_matching_versions()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ppac-packages-{Guid.NewGuid():N}.config");
        File.WriteAllText(path,
            """
            <?xml version="1.0" encoding="utf-8"?>
            <packages>
              <package id="Microsoft.Dynamics.AX.Platform.CompilerPackage" version="7.0.7000.0" targetFramework="net40" />
              <package id="Unrelated.Package" version="1.0.0" targetFramework="net40" />
            </packages>
            """);

        try
        {
            var updated = NuGetFeedService.UpdatePackagesConfig(path,
                [new NuGetPackageFile("x", "microsoft.dynamics.ax.platform.compilerpackage", "7.0.7521.60")]);

            updated.Should().Be(1);
            File.ReadAllText(path).Should().Contain("version=\"7.0.7521.60\"").And.Contain("version=\"1.0.0\"");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void BuildScript_imports_kit_modules_and_embeds_options()
    {
        var service = new UnifiedDevEnvironmentService(new PowerShellRunner());

        var script = service.BuildScript(
            @"C:\Tools\Bootstrap-UnifiedDev",
            new UnifiedDevEnvironmentOptions("Mike's UDE", "D365_FinOps_SCM", "unitedstates", "eastus", DemoData: true, TimeoutMinutes: 120));

        script.Should().Contain(@"C:\Tools\Bootstrap-UnifiedDev\modules\PPEnvironmentSetup.psm1");
        script.Should().Contain(@"C:\Tools\Bootstrap-UnifiedDev\config\defaults.json");
        script.Should().Contain("Invoke-PPEnvironmentProvisioning");
        script.Should().Contain("'Mike''s UDE'");
        script.Should().Contain("D365_FinOps_SCM");
        script.Should().Contain("PPRegion         = 'eastus'");
        script.Should().Contain("PPDemoData       = 'Yes'");
        script.Should().Contain("PPTimeoutMinutes = 120");
    }

    [Fact]
    public void BuildScript_uses_null_region_when_blank()
    {
        var service = new UnifiedDevEnvironmentService(new PowerShellRunner());

        var script = service.BuildScript(
            @"C:\Tools\Bootstrap-UnifiedDev",
            new UnifiedDevEnvironmentOptions("Dev", "D365_FinOps_Finance", "europe", "", DemoData: false, TimeoutMinutes: 90));

        script.Should().Contain("PPRegion         = $null");
        script.Should().Contain("PPDemoData       = 'No'");
    }

    [Fact]
    public void BuildArguments_existing_environment_passes_dataverse_url_and_skips_pp_params()
    {
        var arguments = DevBoxBootstrapService.BuildArguments(new DevBoxBootstrapOptions(
            CreateNewEnvironment: false,
            DataverseUrl: "https://proenergy-mig.crm.dynamics.com/",
            VisualStudioEdition: "Enterprise",
            AuthMethod: "Interactive",
            TemplateId: null,
            DisplayName: null,
            Location: null,
            Region: null,
            DemoData: false,
            TimeoutMinutes: 90,
            InstallDgml: true,
            InstallSevenZip: false));

        arguments.Should().ContainInOrder("-EnvironmentMode", "Existing");
        arguments.Should().ContainInOrder("-DataverseUrl", "https://proenergy-mig.crm.dynamics.com/");
        arguments.Should().ContainInOrder("-VSEdition", "Enterprise");
        arguments.Should().ContainInOrder("-InstallDGML", "Yes");
        arguments.Should().ContainInOrder("-InstallSevenZip", "No");
        arguments.Should().NotContain("-PPTemplate");
    }

    [Fact]
    public void BuildArguments_create_new_passes_pp_params_and_skips_dataverse_url()
    {
        var arguments = DevBoxBootstrapService.BuildArguments(new DevBoxBootstrapOptions(
            CreateNewEnvironment: true,
            DataverseUrl: "https://ignored.crm.dynamics.com/",
            VisualStudioEdition: "Community",
            AuthMethod: "DeviceCode",
            TemplateId: "D365_FinOps_Finance",
            DisplayName: "MyDevEnv",
            Location: "unitedstates",
            Region: "eastus",
            DemoData: true,
            TimeoutMinutes: 120,
            InstallDgml: false,
            InstallSevenZip: true));

        arguments.Should().ContainInOrder("-EnvironmentMode", "CreateNew");
        arguments.Should().ContainInOrder("-PPTemplate", "D365_FinOps_Finance");
        arguments.Should().ContainInOrder("-PPDisplayName", "MyDevEnv");
        arguments.Should().ContainInOrder("-PPRegion", "eastus");
        arguments.Should().ContainInOrder("-PPDemoData", "Yes");
        arguments.Should().ContainInOrder("-PPTimeoutMinutes", "120");
        arguments.Should().NotContain("-DataverseUrl");
    }

    [Fact]
    public void FindLatestLog_returns_newest_matching_log_after_start()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"ppac-logs-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var old = Path.Combine(dir, "UnifiedDevBootstrap-old.log");
            File.WriteAllText(old, "old");
            File.SetLastWriteTime(old, DateTime.Now.AddHours(-2));
            File.WriteAllText(Path.Combine(dir, "unrelated.log"), "x");
            var current = Path.Combine(dir, "UnifiedDevBootstrap-current.log");
            File.WriteAllText(current, "current");

            DevBoxBootstrapService.FindLatestLog(dir, DateTime.Now.AddMinutes(-5)).Should().Be(current);
            DevBoxBootstrapService.FindLatestLog(dir, DateTime.Now.AddMinutes(5)).Should().BeNull();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ResolveLogDirectory_reads_kit_config_and_falls_back_to_temp()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"ppac-kit-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(folder, "config"));
        try
        {
            File.WriteAllText(
                Path.Combine(folder, "config", "defaults.json"),
                """{"paths":{"logDir":"D:\\Logs"}}""");

            DevBoxBootstrapService.ResolveLogDirectory(folder).Should().Be(@"D:\Logs");
            DevBoxBootstrapService.ResolveLogDirectory(Path.Combine(folder, "nope")).Should().Be(@"C:\Temp");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task VerifyAsync_runs_script_with_verify_flag()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"ppac-kit-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Bootstrap-UnifiedDev.ps1"), "# stub");
        var runner = new FakeCommandRunner();
        var service = new DevBoxBootstrapService(runner);

        try
        {
            await service.VerifyAsync(folder, null, CancellationToken.None);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        runner.Calls.Should().ContainSingle();
        runner.Calls[0].FileName.Should().Be("powershell.exe");
        runner.Calls[0].Arguments.Should().ContainInOrder("-File", Path.Combine(folder, "Bootstrap-UnifiedDev.ps1"), "-Verify");
    }
}

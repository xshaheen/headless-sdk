using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Xunit;
using static Headless.NET.Sdk.Tests.Integrations.DotNetCommand;

namespace Headless.NET.Sdk.Tests.Integrations;

public sealed class ContractTargetFrameworksTests(HeadlessSdkPackageFixture fixture) : ContractConsumerBehaviorTests
{
    [Fact]
    public async Task should_require_an_explicit_target_framework()
    {
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: null,
            includePackageReference: false
        );

        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} -p:HeadlessInferTargetFramework=true -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("TargetFramework", result.Output, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("netstandard2.0")]
    [InlineData("net8.0")]
    [InlineData("net9.0")]
    [InlineData("net10.0")]
    [InlineData("net11.0")]
    public async Task should_not_restrict_consumer_target_frameworks(string targetFramework)
    {
        // A targeting pack newer than the consumer SDK does not exist, so net11.0 needs SDK 11.
        Assert.SkipUnless(
            targetFramework != "net11.0" || TestRepository.ConsumerSdkMajor >= 11,
            "A net11.0 consumer needs the .NET 11 SDK."
        );

        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: targetFramework,
            includePackageReference: false
        );

        var result = await project.BuildWithBinLogAsync(
            $"--no-incremental -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        // This build has failed intermittently with restore reporting nothing to restore (no
        // project.assets.json, NETSDK1004); keep what the next failure leaves behind.
        await project.AttachEvidenceWhenFailedAsync(result, $"target-framework-{targetFramework}");
        Assert.True(result.ExitCode == 0, result.Output);
        var properties = await project.EvaluateHeadlessPropertiesAsync();
        Assert.Equal(targetFramework, properties["TargetFramework"]);
        Assert.Equal("Headless.NET.Sdk", properties["HeadlessSdkName"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task should_build_a_multi_targeted_project_including_net11_with_analyzers_as_errors_on_ci(
        bool usePackageReference
    )
    {
        // net11.0 is where SDK 11 starts applying the .NET 11 analyzer rules to AnalysisLevel=latest-all,
        // so this guards the mandatory analyzer contract against new warnings on the newest target.
        Assert.SkipUnless(TestRepository.ConsumerSdkMajor >= 11, "A net11.0 consumer needs the .NET 11 SDK.");

        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: usePackageReference ? "Microsoft.NET.Sdk" : $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: "net10.0",
            includePackageReference: usePackageReference,
            extraProperties: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ContinuousIntegrationBuild"] = "true",
            }
        );
        await WriteProjectAsync(
            project,
            $$"""
            <Project Sdk="{{(usePackageReference ? "Microsoft.NET.Sdk" : $"Headless.NET.Sdk/{fixture.PackageVersion}")}}">
              <PropertyGroup>
                <TargetFrameworks>net10.0;net11.0</TargetFrameworks>
                <Nullable>enable</Nullable>
                <ContinuousIntegrationBuild>true</ContinuousIntegrationBuild>
              </PropertyGroup>
              {{(
                usePackageReference
                    ? $"<ItemGroup><PackageReference Include=\"Headless.NET.Sdk\" Version=\"{fixture.PackageVersion}\" PrivateAssets=\"all\" /></ItemGroup>"
                    : string.Empty
            )}}
            </Project>
            """,
            new Dictionary<string, string>(StringComparer.Ordinal)
        );

        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains("net11.0", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task should_keep_end_of_life_target_framework_warnings_non_fatal_on_ci()
    {
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: "net6.0",
            includePackageReference: false
        );

        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental -p:CI=true -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains("NETSDK1138", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task should_keep_late_ci_end_of_life_warnings_visible_and_non_fatal(bool useDirectoryBuildProps)
    {
        var extraProperties = useDirectoryBuildProps
            ? null
            : new Dictionary<string, string>(StringComparer.Ordinal) { ["ContinuousIntegrationBuild"] = "true" };
        var additionalFiles = useDirectoryBuildProps
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Directory.Build.props"] =
                    "<Project><PropertyGroup><ContinuousIntegrationBuild>true</ContinuousIntegrationBuild></PropertyGroup></Project>",
            }
            : null;

        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: "net6.0",
            includePackageReference: false,
            extraProperties: extraProperties,
            additionalFiles: additionalFiles
        );

        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains("NETSDK1138", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("error NETSDK1138", result.Output, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("project-sdk", "-p:ContinuousIntegrationBuild=true -p:MSBuildTreatWarningsAsErrors=true")]
    [InlineData("additional-sdk", "-p:ContinuousIntegrationBuild=true -p:MSBuildTreatWarningsAsErrors=true")]
    [InlineData("package-reference", "-p:ContinuousIntegrationBuild=true -p:MSBuildTreatWarningsAsErrors=true")]
    [InlineData("package-reference", "-c Release -p:MSBuildTreatWarningsAsErrors=true")]
    public async Task should_keep_exempt_msbuild_warnings_as_warnings_in_outer_and_inner_builds(
        string consumptionMode,
        string gate
    )
    {
        // Tasks report these codes to MSBuild, which reads its own copy of the exemption list. The outer build of
        // a multi-targeting project never makes that copy, and a package's targets load after it is made.
        await using var project = await CreateExecutableAsync(
            fixture,
            consumptionMode,
            "Headless.NET.Sdk",
            "net9.0;net10.0",
            "<NuGetAuditMode>all</NuGetAuditMode>",
            """
            <Target Name="ReportInner" BeforeTargets="CoreCompile">
              <Warning Code="NETSDK1138" Text="Inner" />
              <Warning Code="NETSDK1238" Text="Inner" />
            </Target>
            <Target Name="ReportOuter" BeforeTargets="DispatchToInnerBuilds">
              <Warning Code="NU5100" Text="Outer" />
            </Target>
            """
        );

        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} {gate} -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains("warning NETSDK1138", result.Output, StringComparison.Ordinal);
        Assert.Contains("warning NETSDK1238", result.Output, StringComparison.Ordinal);
        Assert.Contains("warning NU5100", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "-p:CI=true")]
    [InlineData(true, "-p:CI=true")]
    [InlineData(false, "-c Release")]
    [InlineData(false, "-p:TreatWarningsAsErrors=true")]
    [InlineData(true, "-p:TreatWarningsAsErrors=true")]
    [InlineData(false, "-p:MSBuildTreatWarningsAsErrors=true")]
    public async Task should_warn_about_an_outdated_dotnet_sdk_and_never_fail_the_build(
        bool usePackageReference,
        string warningPolicy
    )
    {
        Assert.SkipUnless(TestRepository.ConsumerSdkMajor >= 11, "Only the .NET 11 SDK and later report their status.");

        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: usePackageReference ? "Microsoft.NET.Sdk" : $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: "net10.0",
            includePackageReference: usePackageReference
        );
        await WriteOutdatedSdkStatusAsync(project);

        var build =
            $"build {Quote(project.ProjectFilePath)} --no-incremental {warningPolicy} -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}";
        var result = await project.RunDotNetAsync(build);

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains("warning NETSDK1238", result.Output, StringComparison.Ordinal);
        Assert.Contains("CVE-2099-0001", result.Output, StringComparison.Ordinal);
        Assert.Contains("warning NETSDK1239", result.Output, StringComparison.Ordinal);
        Assert.Contains("warning NETSDK1240", result.Output, StringComparison.Ordinal);

        var optedOut = await project.RunDotNetAsync($"{build} -p:CheckSdkVulnerabilities=false");

        Assert.True(optedOut.ExitCode == 0, optedOut.Output);
        Assert.DoesNotContain("NETSDK12", optedOut.Output, StringComparison.Ordinal);
    }

    // Stands in for the status file the dotnet command downloads. The fresh sentinel stops it from
    // replacing the file with the real status during the build.
    private static async Task WriteOutdatedSdkStatusAsync(ConsumerProject project)
    {
        var sdkVersion = await project.RunDotNetAsync("--version");
        var cache = Path.Combine(project.RootDirectory, "dotnet-cli-home", ".dotnet", "sdk-vulnerability-cache");
        Directory.CreateDirectory(cache);
        await File.WriteAllTextAsync(
            Path.Combine(cache, $"sdk-status-{sdkVersion.Output.Trim()}.json"),
            """
            {
              "IsEol": true,
              "EolDate": "2020-01-01T00:00:00",
              "Cves": [{ "Id": "CVE-2099-0001", "Url": "https://example.test/CVE-2099-0001" }],
              "LatestSdkVersion": "99.0.100",
              "FeatureBandDiscontinued": true
            }
            """,
            TestContext.Current.CancellationToken
        );
        await File.WriteAllTextAsync(
            Path.Combine(cache, ".sentinel"),
            string.Empty,
            TestContext.Current.CancellationToken
        );
    }

    [Fact]
    public async Task should_restore_mandatory_dependencies_for_older_package_reference_consumers()
    {
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            targetFramework: "netstandard1.0"
        );

        var result = await project.RunDotNetAsync(
            $"restore {Quote(project.ProjectFilePath)} -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.True(result.ExitCode == 0, result.Output);
        await AssertMandatoryAnalyzersInAssetsAsync(project);
        var assets = await File.ReadAllTextAsync(project.ProjectAssetsPath, TestContext.Current.CancellationToken);
        Assert.Contains("\"Microsoft.Sbom.Targets/", assets, StringComparison.Ordinal);
    }
}

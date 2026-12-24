using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;
using static Headless.NET.Sdk.Tests.Integrations.DotNetCommand;

#nullable enable

namespace Headless.NET.Sdk.Tests.Integrations;

// Which Asp.Versioning analyzers the compiler receives, read from the Analyzer items after a build. The consumer
// gets the package through a project reference, which excludes analyzers, as most packages that depend on it do.
public sealed class ContractApiVersioningAnalyzersTests(HeadlessSdkPackageFixture fixture)
    : ContractConsumerBehaviorTests
{
    private const string VersioningReference =
        """<PackageReference Include="Asp.Versioning.Abstractions" Version="10.2.1" />""";

    [Theory]
    [InlineData("project-sdk", false)]
    [InlineData("project-sdk", true)]
    [InlineData("package-reference", false)]
    [InlineData("package-reference", true)]
    [InlineData("additional-sdk", false)]
    [InlineData("additional-sdk", true)]
    [InlineData("global-json", false)]
    [InlineData("global-json", true)]
    public async Task should_drop_versioning_analyzers_when_the_package_is_only_transitive(
        string consumptionMode,
        bool multiTargeting
    )
    {
        var frameworks = multiTargeting ? new[] { "net8.0", "net10.0" } : ["net10.0"];
        await using var project = await CreateConsumerAsync(consumptionMode, "Headless.NET.Sdk", frameworks);

        foreach (var framework in frameworks)
        {
            Assert.Empty(await BuildAndReadVersioningAnalyzersAsync(project, framework));
        }
    }

    [Theory]
    [InlineData("project-sdk", VersioningReference, "")]
    [InlineData("package-reference", VersioningReference, "")]
    [InlineData("additional-sdk", VersioningReference, "")]
    [InlineData("global-json", VersioningReference, "")]
    [InlineData("project-sdk", "", "<EnableApiVersioningAnalyzers>true</EnableApiVersioningAnalyzers>")]
    [InlineData("package-reference", "", "<EnableApiVersioningAnalyzers>true</EnableApiVersioningAnalyzers>")]
    public async Task should_keep_versioning_analyzers_when_the_project_references_or_requests_them(
        string consumptionMode,
        string reference,
        string properties
    )
    {
        await using var project = await CreateConsumerAsync(
            consumptionMode,
            "Headless.NET.Sdk",
            ["net10.0"],
            reference,
            properties
        );

        Assert.Equal(["Asp.Versioning.Analyzers"], await BuildAndReadVersioningAnalyzersAsync(project, "net10.0"));
    }

    [Fact]
    public async Task should_drop_versioning_analyzers_when_the_project_turns_them_off()
    {
        await using var project = await CreateConsumerAsync(
            "project-sdk",
            "Headless.NET.Sdk",
            ["net10.0"],
            VersioningReference,
            "<EnableApiVersioningAnalyzers>false</EnableApiVersioningAnalyzers>"
        );

        Assert.Empty(await BuildAndReadVersioningAnalyzersAsync(project, "net10.0"));
    }

    [Theory]
    [InlineData("Headless.NET.Sdk.Web")]
    [InlineData("Headless.NET.Sdk.Test")]
    [InlineData("Headless.NET.Sdk.Razor")]
    public async Task should_drop_versioning_analyzers_when_project_uses_a_satellite(string packageId)
    {
        await using var project = await CreateConsumerAsync("project-sdk", packageId, ["net10.0"]);

        Assert.Empty(await BuildAndReadVersioningAnalyzersAsync(project, "net10.0"));
    }

    private async Task<ConsumerProject> CreateConsumerAsync(
        string consumptionMode,
        string packageId,
        string[] targetFrameworks,
        string reference = "",
        string properties = ""
    )
    {
        var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            includePackageReference: false
        );
        var headlessReference = string.Equals(consumptionMode, "package-reference", StringComparison.Ordinal)
            ? $"""<PackageReference Include="{packageId}" Version="{fixture.PackageVersion}" PrivateAssets="all" />"""
            : "";
        var (sdk, header) = consumptionMode switch
        {
            "project-sdk" => ($"{packageId}/{fixture.PackageVersion}", ""),
            "global-json" => (packageId, ""),
            "additional-sdk" => (
                "Microsoft.NET.Sdk",
                $"""<Sdk Name="{packageId}" Version="{fixture.PackageVersion}" />"""
            ),
            "package-reference" => ("Microsoft.NET.Sdk", ""),
            _ => throw new ArgumentOutOfRangeException(nameof(consumptionMode), consumptionMode, message: null),
        };
        // Both projects declare TargetFrameworks, so the reference resolves the same way for one framework or two.
        var frameworks = $"<TargetFrameworks>{string.Join(';', targetFrameworks)}</TargetFrameworks>";
        Directory.CreateDirectory(Path.Combine(project.RootDirectory, "library"));
        await WriteProjectAsync(
            project,
            $"""
            <Project Sdk="{sdk}">
              {header}
              <PropertyGroup>
                {frameworks}
                <OutputType>Exe</OutputType>
                {properties}
              </PropertyGroup>
              <ItemGroup>
                <Compile Remove="library/**" />
                <ProjectReference Include="library/VersionedLibrary.csproj" />
                {headlessReference}
                {reference}
              </ItemGroup>
            </Project>
            """,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Program.cs"] = "return 0;",
                ["library/VersionedLibrary.csproj"] = $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>{frameworks}</PropertyGroup>
                  <ItemGroup>{VersioningReference}</ItemGroup>
                </Project>
                """,
                ["library/Library.cs"] = "public sealed class Library;",
            }
        );

        if (string.Equals(consumptionMode, "global-json", StringComparison.Ordinal))
        {
            await File.WriteAllTextAsync(
                Path.Combine(project.RootDirectory, "global.json"),
                $$"""
                {
                  {{TestRepository.ConsumerSdkPinJson}}
                  "msbuild-sdks": { "{{packageId}}": "{{fixture.PackageVersion}}" }
                }
                """,
                Encoding.UTF8,
                TestContext.Current.CancellationToken
            );
        }

        var restore = await project.RunDotNetAsync(
            $"restore {Quote(project.ProjectFilePath)} -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );
        await project.AttachEvidenceWhenFailedAsync(restore, "restore");
        Assert.True(restore.ExitCode == 0, restore.Output);
        return project;
    }

    private static async Task<string[]> BuildAndReadVersioningAnalyzersAsync(
        ConsumerProject project,
        string targetFramework
    )
    {
        // A file of its own: build warnings share the console with the items.
        var itemsPath = Path.Combine(project.RootDirectory, $"analyzers-{targetFramework}.json");
        // Without -t, -getItem only evaluates the project, and the package analyzers are resolved by a target.
        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-restore -t:Build -f {targetFramework} -getItem:Analyzer -getResultOutputFile:{Quote(itemsPath)}"
        );
        await project.AttachEvidenceWhenFailedAsync(result, targetFramework);
        Assert.True(result.ExitCode == 0, result.Output);
        using var build = JsonDocument.Parse(
            await File.ReadAllTextAsync(itemsPath, TestContext.Current.CancellationToken)
        );
        var analyzers = build
            .RootElement.GetProperty("Items")
            .GetProperty("Analyzer")
            .EnumerateArray()
            .Select(item => item.GetProperty("Filename").GetString()!)
            .ToArray();

        // Guards against an empty result that only means the build resolved no analyzers.
        Assert.Contains("Meziantou.Analyzer", analyzers);
        return [.. analyzers.Where(name => name.StartsWith("Asp.Versioning", StringComparison.Ordinal))];
    }
}

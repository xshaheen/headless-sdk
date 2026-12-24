using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;
using static Headless.NET.Sdk.Tests.Integrations.DotNetCommand;

#nullable enable

namespace Headless.NET.Sdk.Tests.Integrations;

// The commit stamp (MinVer version, commit id, SourceLink file) changes the compiler's inputs after every commit.
// Local builds leave it out; builds whose output can leave the machine keep it. Each consumer is a git repository
// tagged 2.3.4, so MinVer reports 2.3.5-alpha.0.<commits since the tag> when it runs.
public sealed class ContractVersionStampTests(HeadlessSdkPackageFixture fixture) : ContractConsumerBehaviorTests
{
    private const string EntryPoint = "return 0;";
    private const string UnstampedVersion = "1.0.0";

    // Reported by the banned-symbol list, so it appears only when the compile ran the analyzers.
    private const string EntryPointWithFinding = "System.Console.WriteLine(System.DateTime.Now); return 0;";

    [Theory]
    [InlineData("project-sdk", false)]
    [InlineData("project-sdk", true)]
    [InlineData("package-reference", false)]
    [InlineData("package-reference", true)]
    [InlineData("additional-sdk", false)]
    [InlineData("additional-sdk", true)]
    [InlineData("global-json", false)]
    [InlineData("global-json", true)]
    public async Task should_not_recompile_after_a_commit_when_build_is_local(
        string consumptionMode,
        bool multiTargeting
    )
    {
        var frameworks = multiTargeting ? new[] { "net8.0", "net10.0" } : ["net10.0"];
        await using var project = await CreateRepositoryAsync(
            consumptionMode,
            "Headless.NET.Sdk",
            string.Join(';', frameworks)
        );
        await RunAsync(project, "build");
        var compiledAt = frameworks.Select(framework => ReadCompileTime(project, framework)).ToArray();

        await CommitAsync(project);
        await RunAsync(project, "build");

        Assert.Equal(compiledAt, frameworks.Select(framework => ReadCompileTime(project, framework)));
        Assert.All(frameworks, framework =>
        {
            Assert.Equal(UnstampedVersion, ReadInformationalVersion(project, framework));
            Assert.False(File.Exists(GetSourceLinkPath(project, framework)));
        });
    }

    [Theory]
    [InlineData("project-sdk", "build", "-p:StampVersion=true")]
    [InlineData("package-reference", "build", "-p:StampVersion=true")]
    [InlineData("additional-sdk", "build", "-p:StampVersion=true")]
    [InlineData("global-json", "build", "-p:StampVersion=true")]
    [InlineData("project-sdk", "build", "-p:ContinuousIntegrationBuild=true")]
    [InlineData("package-reference", "build", "-p:ContinuousIntegrationBuild=true")]
    [InlineData("additional-sdk", "build", "-p:ContinuousIntegrationBuild=true")]
    [InlineData("project-sdk", "build", "-p:GeneratePackageOnBuild=true")]
    [InlineData("project-sdk", "build", "-p:DeployOnBuild=true")]
    [InlineData("project-sdk", "pack", "-c Debug")]
    [InlineData("package-reference", "pack", "-c Debug")]
    [InlineData("additional-sdk", "pack", "-c Debug")]
    [InlineData("project-sdk", "publish", "-c Debug")]
    [InlineData("package-reference", "publish", "-c Debug")]
    [InlineData("additional-sdk", "publish", "-c Debug")]
    public async Task should_stamp_the_commit_when_output_can_leave_the_machine(
        string consumptionMode,
        string command,
        string arguments
    )
    {
        await using var project = await CreateRepositoryAsync(consumptionMode, "Headless.NET.Sdk", "net10.0");
        // An unstamped build first: the stamp must also reach a project that is otherwise up to date.
        await RunAsync(project, "build");
        var commit = await CommitAsync(project);

        await RunAsync(project, command, arguments);

        await AssertStampedAsync(project, $"2.3.5-alpha.0.1+{commit}", commit);
    }

    [Fact]
    public async Task should_stamp_the_commit_when_a_ci_provider_is_detected()
    {
        await using var project = await CreateRepositoryAsync(
            "project-sdk",
            "Headless.NET.Sdk",
            "net10.0",
            environment: new Dictionary<string, string>(StringComparer.Ordinal) { ["CI"] = "true" }
        );
        var commit = await CommitAsync(project);

        // StampVersion=false is not a way to ship CI output without its commit.
        await RunAsync(project, "build", "-p:StampVersion=false");

        await AssertStampedAsync(project, $"2.3.5-alpha.0.1+{commit}", commit);
    }

    // Evaluated, not built: every satellite packs the same files, and a desktop project builds only on Windows.
    [Theory]
    [InlineData("Headless.NET.Sdk.Web", "net10.0")]
    [InlineData("Headless.NET.Sdk.Test", "net10.0")]
    [InlineData("Headless.NET.Sdk.Razor", "net10.0")]
    [InlineData("Headless.NET.Sdk.BlazorWebAssembly", "net10.0")]
    [InlineData("Headless.NET.Sdk.WindowsDesktop", "net10.0-windows")]
    public async Task should_leave_the_stamp_out_only_locally_when_project_uses_a_satellite(
        string packageId,
        string targetFramework
    )
    {
        await using var project = await CreateRepositoryAsync("project-sdk", packageId, targetFramework);

        Assert.Equal(("true", "false", "false"), await EvaluateStampAsync(project));
        Assert.Equal(("", "true", "true"), await EvaluateStampAsync(project, "-p:ContinuousIntegrationBuild=true"));
    }

    [Theory]
    [InlineData("project-sdk", "project")]
    [InlineData("package-reference", "project")]
    [InlineData("additional-sdk", "project")]
    [InlineData("global-json", "project")]
    [InlineData("project-sdk", "Directory.Build.props")]
    [InlineData("package-reference", "Directory.Build.props")]
    [InlineData("global-json", "Directory.Build.props")]
    public async Task should_keep_consumer_values_when_the_consumer_sets_them(string consumptionMode, string location)
    {
        await using var stamped = await CreateWithPropertiesAsync(
            """
            <MinVerSkip>false</MinVerSkip>
            <IncludeSourceRevisionInInformationalVersion>true</IncludeSourceRevisionInInformationalVersion>
            <EnableSourceLink>true</EnableSourceLink>
            """
        );
        await using var unstamped = await CreateWithPropertiesAsync(
            """
            <MinVerSkip>true</MinVerSkip>
            <IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>
            <EnableSourceLink>false</EnableSourceLink>
            """
        );

        Assert.Equal(("false", "true", "true"), await EvaluateStampAsync(stamped));
        Assert.Equal(("true", "false", "false"), await EvaluateStampAsync(unstamped, "-p:StampVersion=true"));

        async Task<ConsumerProject> CreateWithPropertiesAsync(string properties)
        {
            var inProject = string.Equals(location, "project", StringComparison.Ordinal);
            var project = await CreateRepositoryAsync(
                consumptionMode,
                "Headless.NET.Sdk",
                "net10.0",
                properties: inProject ? properties : ""
            );

            if (!inProject)
            {
                await File.WriteAllTextAsync(
                    Path.Combine(project.RootDirectory, location),
                    $"<Project><PropertyGroup>{properties}</PropertyGroup></Project>",
                    Encoding.UTF8,
                    TestContext.Current.CancellationToken
                );
            }

            // A PackageReference takes effect only after restore has written its imports.
            await RunAsync(project, "restore");
            return project;
        }
    }

    [Fact]
    public async Task should_apply_a_minver_version_override_when_build_is_local()
    {
        await using var project = await CreateRepositoryAsync("project-sdk", "Headless.NET.Sdk", "net10.0");

        await RunAsync(project, "build", "-p:MinVerVersionOverride=7.8.9");

        Assert.Equal("7.8.9", ReadInformationalVersion(project, "net10.0"));
    }

    [Theory]
    [InlineData("project-sdk", false)]
    [InlineData("project-sdk", true)]
    [InlineData("package-reference", false)]
    [InlineData("package-reference", true)]
    [InlineData("additional-sdk", false)]
    [InlineData("global-json", false)]
    public async Task should_compile_copyright_without_the_build_year_when_copyright_is_not_set(
        string consumptionMode,
        bool multiTargeting
    )
    {
        var frameworks = multiTargeting ? new[] { "net8.0", "net10.0" } : ["net10.0"];
        // No Company: SDK-form consumption evaluates before the .NET SDK defaults it to the assembly name.
        await using var project = await CreateRepositoryAsync(
            consumptionMode,
            "Headless.NET.Sdk",
            string.Join(';', frameworks)
        );

        await RunAsync(project, "build");

        Assert.All(frameworks, framework =>
            Assert.Equal("Copyright © ConsumerProject", ReadCopyright(project, framework))
        );
    }

    [Theory]
    [InlineData("project-sdk", "<Authors>Jane Doe</Authors>", "Copyright © Jane Doe")]
    [InlineData("package-reference", "<Authors>Jane Doe</Authors>", "Copyright © Jane Doe")]
    [InlineData("project-sdk", "<AssemblyName>Custom.Assembly</AssemblyName>", "Copyright © Custom.Assembly")]
    [InlineData("package-reference", "<AssemblyName>Custom.Assembly</AssemblyName>", "Copyright © Custom.Assembly")]
    public async Task should_name_the_same_copyright_owner_in_every_mode_when_company_is_not_set(
        string consumptionMode,
        string properties,
        string expected
    )
    {
        Assert.Equal(expected, await EvaluateCopyrightAsync(consumptionMode, properties));
    }

    [Theory]
    [InlineData("project-sdk")]
    [InlineData("package-reference")]
    public async Task should_leave_copyright_empty_when_copyright_support_is_disabled(string consumptionMode)
    {
        const string properties = "<Company>Contoso</Company><DisableSupportCopyright>true</DisableSupportCopyright>";

        Assert.Equal("", await EvaluateCopyrightAsync(consumptionMode, properties));
    }

    [Fact]
    public async Task should_compile_copyright_without_the_build_year_when_consumer_is_a_file_app()
    {
        await using var project = await CreateRepositoryAsync("project-sdk", "Headless.NET.Sdk", "net10.0");
        // The app gets its own folder, away from the project file next to the repository's root.
        var appDirectory = Path.Combine(project.RootDirectory, "app");
        Directory.CreateDirectory(appDirectory);
        var appPath = Path.Combine(appDirectory, "copyright-app.cs");
        await File.WriteAllTextAsync(
            appPath,
            $$"""
            #:sdk Headless.NET.Sdk@{{fixture.PackageVersion}}
            #:property Company=Contoso

            using System.Reflection;

            var copyright = Assembly
                .GetExecutingAssembly()
                .GetCustomAttribute<AssemblyCopyrightAttribute>()!
                .Copyright;
            // The console's encoding need not carry the copyright sign.
            Console.WriteLine($"copyright={copyright.Replace("©", "(c)", StringComparison.Ordinal)};");
            """,
            Encoding.UTF8,
            TestContext.Current.CancellationToken
        );

        var result = await project.RunDotNetAsync($"run --file {Quote(appPath)}");

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains("copyright=Copyright (c) Contoso;", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("#:property StampVersion=true", true)]
    public async Task should_stamp_a_file_app_only_when_it_asks_for_the_stamp(string directive, bool stamped)
    {
        await using var project = await CreateRepositoryAsync("project-sdk", "Headless.NET.Sdk", "net10.0");
        // The app gets its own folder, away from the project file next to the repository's root.
        var appDirectory = Path.Combine(project.RootDirectory, "app");
        Directory.CreateDirectory(appDirectory);
        var appPath = Path.Combine(appDirectory, "stamp-app.cs");
        await File.WriteAllTextAsync(
            appPath,
            $$"""
            #:sdk Headless.NET.Sdk@{{fixture.PackageVersion}}
            #:package MinVer@{{TestRepository.ReadCentralPackageVersion("MinVer")}}
            {{directive}}

            using System.Reflection;

            var version = Assembly
                .GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
                .InformationalVersion;
            Console.WriteLine($"version={version};");
            """,
            Encoding.UTF8,
            TestContext.Current.CancellationToken
        );
        var commit = await CommitAsync(project);

        var result = await project.RunDotNetAsync($"run --file {Quote(appPath)}");

        Assert.True(result.ExitCode == 0, result.Output);
        var expected = stamped ? $"2.3.5-alpha.0.1+{commit}" : UnstampedVersion;
        Assert.Contains($"version={expected};", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("project-sdk", "-p:RunAnalyzersDuringBuild=false")]
    [InlineData("package-reference", "-p:RunAnalyzersDuringBuild=false")]
    [InlineData("additional-sdk", "-p:RunAnalyzersDuringBuild=false")]
    [InlineData("project-sdk", "-p:RunAnalyzers=false")]
    public async Task should_report_findings_when_the_previous_build_skipped_analyzers(
        string consumptionMode,
        string skipAnalyzers
    )
    {
        await using var project = await CreateRepositoryAsync(
            consumptionMode,
            "Headless.NET.Sdk",
            "net10.0",
            entryPoint: EntryPointWithFinding
        );

        var skipped = await RunAsync(project, "build", skipAnalyzers);
        var analyzed = await RunAsync(project, "build");

        Assert.DoesNotContain("RS0030", skipped, StringComparison.Ordinal);
        Assert.Contains("RS0030", analyzed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task should_not_recompile_when_a_scoped_build_leaves_the_project_out()
    {
        await using var project = await CreateRepositoryAsync("project-sdk", "Headless.NET.Sdk", "net10.0");
        var scopePath = Path.Combine(project.RootDirectory, "analyze-projects.txt");
        await File.WriteAllTextAsync(scopePath, "AnotherProject", Encoding.UTF8, TestContext.Current.CancellationToken);
        await RunAsync(project, "build");
        var compiledAt = ReadCompileTime(project, "net10.0");

        await RunAsync(project, "build", $"-p:HeadlessAnalyzeProjectsFile={Quote(scopePath)}");

        Assert.Equal(compiledAt, ReadCompileTime(project, "net10.0"));
    }

    private async Task<string> EvaluateCopyrightAsync(string consumptionMode, string properties)
    {
        await using var project = await CreateRepositoryAsync(
            consumptionMode,
            "Headless.NET.Sdk",
            "net10.0",
            properties: properties
        );
        // A PackageReference takes effect only after restore has written its imports.
        await RunAsync(project, "restore");

        var result = await project.RunDotNetAsync(
            $"msbuild {Quote(project.ProjectFilePath)} -getProperty:Copyright -nologo"
        );

        Assert.True(result.ExitCode == 0, result.Output);
        return result.Output.Trim();
    }

    private async Task<ConsumerProject> CreateRepositoryAsync(
        string consumptionMode,
        string packageId,
        string targetFrameworks,
        string properties = "",
        string entryPoint = EntryPoint,
        IReadOnlyDictionary<string, string>? environment = null
    )
    {
        var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            includePackageReference: false,
            environmentOverrides: environment
        );
        var minVerVersion = TestRepository.ReadCentralPackageVersion("MinVer");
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
        var frameworkProperty = targetFrameworks.Contains(';', StringComparison.Ordinal)
            ? "TargetFrameworks"
            : "TargetFramework";
        await WriteProjectAsync(
            project,
            $"""
            <Project Sdk="{sdk}">
              {header}
              <PropertyGroup>
                <{frameworkProperty}>{targetFrameworks}</{frameworkProperty}>
                <OutputType>Exe</OutputType>
                {properties}
              </PropertyGroup>
              <ItemGroup>
                {headlessReference}
                <PackageReference Include="MinVer" Version="{minVerVersion}" PrivateAssets="all" />
              </ItemGroup>
            </Project>
            """,
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Program.cs"] = entryPoint }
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

        // SourceLink writes its file only for a repository with a remote it knows. Nothing contacts the remote.
        await RunGitAsync(project, "init", "--quiet");
        await RunGitAsync(project, "remote", "add", "origin", "https://github.com/example/consumer.git");
        await CommitAsync(project);
        await RunGitAsync(project, "tag", "2.3.4");

        return project;
    }

    private static async Task<string> CommitAsync(ConsumerProject project)
    {
        await RunGitAsync(project, "commit", "--quiet", "--allow-empty", "--message", "change");
        return await RunGitAsync(project, "rev-parse", "HEAD");
    }

    private static async Task<string> RunGitAsync(ConsumerProject project, params string[] arguments)
    {
        // The machine's git settings (signing, hooks, tag signing) must not reach the consumer repository.
        var startInfo = new ProcessStartInfo("git", arguments)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            WorkingDirectory = project.RootDirectory,
        };
        // A git hook that runs this suite exports the outer repository's location.
        foreach (
            var name in startInfo
                .Environment.Keys.Where(name => name.StartsWith("GIT_", StringComparison.Ordinal))
                .ToArray()
        )
        {
            startInfo.Environment.Remove(name);
        }

        startInfo.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        startInfo.Environment["GIT_CONFIG_GLOBAL"] = OperatingSystem.IsWindows() ? "NUL" : "/dev/null";
        startInfo.Environment["GIT_AUTHOR_NAME"] = startInfo.Environment["GIT_COMMITTER_NAME"] = "consumer";
        startInfo.Environment["GIT_AUTHOR_EMAIL"] = startInfo.Environment["GIT_COMMITTER_EMAIL"] =
            "consumer@example.com";

        using var process = Process.Start(startInfo)!;
        var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {await error}");
        return (await output).Trim();
    }

    private static async Task<string> RunAsync(ConsumerProject project, string command, string arguments = "")
    {
        var configFile = $"-p:RestoreConfigFile={Quote(project.NuGetConfigPath)}";
        var result = await project.RunDotNetAsync(
            $"{command} {Quote(project.ProjectFilePath)} {arguments} {configFile}"
        );

        // A consumer restore now and then writes no project.assets.json (NETSDK1004); keep what it leaves behind.
        await project.AttachEvidenceWhenFailedAsync(result, command);
        Assert.True(result.ExitCode == 0, result.Output);
        return result.Output;
    }

    private static async Task<(string MinVerSkip, string SourceRevision, string SourceLink)> EvaluateStampAsync(
        ConsumerProject project,
        string arguments = ""
    )
    {
        var result = await project.RunDotNetAsync(
            $"msbuild {Quote(project.ProjectFilePath)} -getProperty:MinVerSkip,IncludeSourceRevisionInInformationalVersion,EnableSourceLink -nologo {arguments}"
        );
        Assert.True(result.ExitCode == 0, result.Output);
        using var evaluation = JsonDocument.Parse(result.Output);
        var properties = evaluation.RootElement.GetProperty("Properties");

        return (
            Read("MinVerSkip"),
            Read("IncludeSourceRevisionInInformationalVersion"),
            // MSBuild ignores the case of a boolean, and the SDK spells its own default `True`.
            Read("EnableSourceLink").ToLowerInvariant()
        );

        string Read(string name) => properties.GetProperty(name).GetString()!;
    }

    private static async Task AssertStampedAsync(ConsumerProject project, string version, string commit)
    {
        Assert.Equal(version, ReadInformationalVersion(project, "net10.0"));
        Assert.Contains(
            commit,
            await File.ReadAllTextAsync(GetSourceLinkPath(project, "net10.0"), TestContext.Current.CancellationToken),
            StringComparison.Ordinal
        );
    }

    // The compiler rewrites this file on every run, also when its content stays the same.
    private static DateTime ReadCompileTime(ConsumerProject project, string framework) =>
        File.GetLastWriteTimeUtc(GetIntermediatePath(project, framework, "ConsumerProject.dll"));

    private static string? ReadInformationalVersion(ConsumerProject project, string framework) =>
        FileVersionInfo.GetVersionInfo(GetIntermediatePath(project, framework, "ConsumerProject.dll")).ProductVersion;

    private static string? ReadCopyright(ConsumerProject project, string framework) =>
        FileVersionInfo.GetVersionInfo(GetIntermediatePath(project, framework, "ConsumerProject.dll")).LegalCopyright;

    private static string GetSourceLinkPath(ConsumerProject project, string framework) =>
        GetIntermediatePath(project, framework, "ConsumerProject.sourcelink.json");

    private static string GetIntermediatePath(ConsumerProject project, string framework, string fileName) =>
        Path.Combine(project.RootDirectory, "obj", "Debug", framework, fileName);
}

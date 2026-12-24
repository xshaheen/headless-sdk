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

// HeadlessMultiHostTestRuntime, read from the runtimeconfig.json the .NET host loads. The evaluated items
// alone would not show which value wins when a consumer sets an option elsewhere.
public sealed class ContractMultiHostTestRuntimeTests(HeadlessSdkPackageFixture fixture) : ContractConsumerBehaviorTests
{
    private const string ServerGc = "System.GC.Server";
    private const string HeapCount = "System.GC.HeapCount";
    private const string NoAffinitize = "System.GC.NoAffinitize";
    private const string CallCountingDelay = "System.Runtime.TieredCompilation.CallCountingDelayMs";
    private const string CallCountThreshold = "System.Runtime.TieredCompilation.CallCountThreshold";

    private const string OptIn = "<HeadlessMultiHostTestRuntime>true</HeadlessMultiHostTestRuntime>";

    private static readonly Dictionary<string, string> _Profile = new(StringComparer.Ordinal)
    {
        [ServerGc] = "true",
        [HeapCount] = "4",
        [NoAffinitize] = "true",
        [CallCountingDelay] = "0",
        [CallCountThreshold] = "100",
    };

    public static TheoryData<string, string, string, string> ConsumerOverrides
    {
        get
        {
            var cases = new TheoryData<string, string, string, string>();
            string[] locations =
            [
                "project",
                "Directory.Build.props",
                "Directory.Build.targets",
                "runtimeconfig.template.json",
            ];

            foreach (var consumptionMode in new[] { "project-sdk", "package-reference" })
            {
                foreach (var location in locations)
                {
                    cases.Add(consumptionMode, location, ServerGc, "false");
                    cases.Add(consumptionMode, location, HeapCount, "2");
                    cases.Add(consumptionMode, location, NoAffinitize, "false");
                    cases.Add(consumptionMode, location, CallCountingDelay, "50");
                    cases.Add(consumptionMode, location, CallCountThreshold, "60");
                }
            }

            return cases;
        }
    }

    [Theory]
    [InlineData("project-sdk", false)]
    [InlineData("project-sdk", true)]
    [InlineData("package-reference", false)]
    [InlineData("package-reference", true)]
    [InlineData("additional-sdk", false)]
    [InlineData("additional-sdk", true)]
    [InlineData("global-json", false)]
    [InlineData("global-json", true)]
    public async Task should_write_the_multi_host_profile_when_a_test_project_opts_in(
        string consumptionMode,
        bool multiTargeting
    )
    {
        var frameworks = multiTargeting ? new[] { "net8.0", "net10.0" } : ["net10.0"];
        await using var project = await CreateExecutableAsync(
            fixture,
            consumptionMode,
            "Headless.NET.Sdk.Test",
            string.Join(';', frameworks),
            properties: OptIn
        );

        await BuildExecutableAsync(project);

        foreach (var framework in frameworks)
        {
            Assert.Equal(_Profile, await ReadProfileAsync(project, framework));
        }
    }

    [Theory]
    [InlineData("Headless.NET.Sdk")]
    [InlineData("Headless.NET.Sdk.Web")]
    public async Task should_write_the_multi_host_profile_when_another_sdk_sets_is_test_project(string packageId)
    {
        await using var project = await CreateExecutableAsync(
            fixture,
            "project-sdk",
            packageId,
            "net10.0",
            properties: $"<IsTestProject>true</IsTestProject>{OptIn}"
        );

        await BuildExecutableAsync(project);

        Assert.Equal(_Profile, await ReadProfileAsync(project, "net10.0"));
    }

    // Evaluated, not built: every satellite packs the same targets file, and a desktop project builds only on
    // Windows.
    [Theory]
    [InlineData("Headless.NET.Sdk.Web", "net10.0")]
    [InlineData("Headless.NET.Sdk.Razor", "net10.0")]
    [InlineData("Headless.NET.Sdk.BlazorWebAssembly", "net10.0")]
    [InlineData("Headless.NET.Sdk.WindowsDesktop", "net10.0-windows")]
    public async Task should_evaluate_each_profile_option_once_when_a_satellite_test_project_opts_in(
        string packageId,
        string targetFramework
    )
    {
        await using var project = await CreateExecutableAsync(
            fixture,
            "project-sdk",
            packageId,
            targetFramework,
            properties: $"<IsTestProject>true</IsTestProject>{OptIn}"
        );

        Assert.Equal(_Profile, await EvaluateProfileItemsAsync(project, project.ProjectFilePath));
    }

    [Fact]
    public async Task should_write_the_multi_host_profile_when_target_framework_is_net11()
    {
        Assert.SkipUnless(TestRepository.ConsumerSdkMajor >= 11, "net11.0 consumers need the .NET 11 SDK.");

        await using var project = await CreateExecutableAsync(
            fixture,
            "project-sdk",
            "Headless.NET.Sdk.Test",
            "net11.0",
            properties: OptIn
        );

        await BuildExecutableAsync(project);

        Assert.Equal(_Profile, await ReadProfileAsync(project, "net11.0"));
    }

    [Fact]
    public async Task should_run_with_the_multi_host_profile_when_a_file_app_test_project_opts_in()
    {
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            includePackageReference: false
        );
        var appPath = Path.Combine(project.RootDirectory, "multi-host-app.cs");
        await File.WriteAllTextAsync(
            appPath,
            $$"""
            #:sdk Headless.NET.Sdk.Test@{{fixture.PackageVersion}}
            #:property HeadlessMultiHostTestRuntime=true

            Console.WriteLine($"server-gc={System.Runtime.GCSettings.IsServerGC};");
            foreach (var name in new[] { "{{HeapCount}}", "{{NoAffinitize}}", "{{CallCountingDelay}}", "{{CallCountThreshold}}" })
            {
                Console.WriteLine($"{name}={AppContext.GetData(name)};");
            }
            """,
            Encoding.UTF8,
            TestContext.Current.CancellationToken
        );

        var result = await project.RunDotNetAsync($"run --file {Quote(appPath)}");

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains("server-gc=True;", result.Output, StringComparison.Ordinal);
        Assert.Contains($"{HeapCount}=4;", result.Output, StringComparison.Ordinal);
        Assert.Contains($"{NoAffinitize}=true;", result.Output, StringComparison.OrdinalIgnoreCase);
        Assert.Contains($"{CallCountingDelay}=0;", result.Output, StringComparison.Ordinal);
        Assert.Contains($"{CallCountThreshold}=100;", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("project-sdk", "")]
    [InlineData("package-reference", "")]
    [InlineData("project-sdk", "<HeadlessMultiHostTestRuntime>false</HeadlessMultiHostTestRuntime>")]
    public async Task should_keep_the_dotnet_runtime_defaults_when_a_test_project_does_not_opt_in(
        string consumptionMode,
        string properties
    )
    {
        await using var project = await CreateExecutableAsync(
            fixture,
            consumptionMode,
            "Headless.NET.Sdk.Test",
            "net10.0",
            properties: properties
        );

        await BuildExecutableAsync(project);

        Assert.Empty(await ReadProfileAsync(project, "net10.0"));
    }

    [Theory]
    [InlineData("project-sdk")]
    [InlineData("package-reference")]
    public async Task should_ignore_the_opt_in_when_project_is_not_a_test_project(string consumptionMode)
    {
        await using var project = await CreateExecutableAsync(
            fixture,
            consumptionMode,
            "Headless.NET.Sdk",
            "net10.0",
            properties: OptIn
        );

        await BuildExecutableAsync(project);

        Assert.Empty(await ReadProfileAsync(project, "net10.0"));
    }

    [Theory]
    [InlineData("project-sdk", "Headless.NET.Sdk.Test", "")]
    [InlineData("package-reference", "Headless.NET.Sdk.Test", "")]
    // A harness that also claims to be a test project is still a library other projects load.
    [InlineData("project-sdk", "Headless.NET.Sdk", "<IsTestProject>true</IsTestProject>")]
    public async Task should_ignore_the_opt_in_when_project_is_a_test_harness(
        string consumptionMode,
        string packageId,
        string properties
    )
    {
        await using var project = await CreateExecutableAsync(
            fixture,
            consumptionMode,
            packageId,
            "net10.0",
            // A harness is a library, which writes no runtimeconfig.json unless it asks for one.
            properties: $"""
            <OutputType>Library</OutputType>
            <IsTestHarnessProject>true</IsTestHarnessProject>
            <GenerateRuntimeConfigurationFiles>true</GenerateRuntimeConfigurationFiles>
            {OptIn}
            {properties}
            """
        );
        File.Delete(Path.Combine(project.RootDirectory, "Program.cs"));

        await BuildExecutableAsync(project);

        Assert.Empty(await ReadProfileAsync(project, "net10.0"));
    }

    // Each case overrides one option, so it also shows that the other four keep the profile's values.
    [Theory]
    [MemberData(nameof(ConsumerOverrides))]
    public async Task should_keep_the_consumer_value_when_the_consumer_sets_one_profile_option(
        string consumptionMode,
        string location,
        string option,
        string value
    )
    {
        var isTemplate = string.Equals(location, "runtimeconfig.template.json", StringComparison.Ordinal);
        await using var project = await CreateOverridingConsumerAsync(
            consumptionMode,
            "Headless.NET.Sdk.Test",
            location,
            isTemplate
                ? $$"""{ "configProperties": { "{{option}}": {{value}} } }"""
                : $"""<ItemGroup><RuntimeHostConfigurationOption Include="{option}" Value="{value}" /></ItemGroup>"""
        );

        await BuildExecutableAsync(project, "-warnaserror");

        var expected = new Dictionary<string, string>(_Profile, StringComparer.Ordinal) { [option] = value };
        Assert.Equal(expected, await ReadProfileAsync(project, "net10.0"));
    }

    // Microsoft's targets turn this property into the System.GC.Server option, and the Web SDK defaults it to true.
    [Theory]
    [InlineData("project-sdk", "Headless.NET.Sdk.Test", "project")]
    [InlineData("package-reference", "Headless.NET.Sdk.Test", "project")]
    [InlineData("project-sdk", "Headless.NET.Sdk.Test", "Directory.Build.props")]
    [InlineData("package-reference", "Headless.NET.Sdk.Test", "Directory.Build.props")]
    [InlineData("project-sdk", "Headless.NET.Sdk.Test", "Directory.Build.targets")]
    [InlineData("package-reference", "Headless.NET.Sdk.Test", "Directory.Build.targets")]
    [InlineData("project-sdk", "Headless.NET.Sdk.Web", "project")]
    [InlineData("package-reference", "Headless.NET.Sdk.Web", "project")]
    [InlineData("project-sdk", "Headless.NET.Sdk.Web", "Directory.Build.props")]
    [InlineData("package-reference", "Headless.NET.Sdk.Web", "Directory.Build.props")]
    [InlineData("project-sdk", "Headless.NET.Sdk.Web", "Directory.Build.targets")]
    [InlineData("package-reference", "Headless.NET.Sdk.Web", "Directory.Build.targets")]
    public async Task should_keep_workstation_gc_when_the_consumer_turns_server_garbage_collection_off(
        string consumptionMode,
        string packageId,
        string location
    )
    {
        await using var project = await CreateOverridingConsumerAsync(
            consumptionMode,
            packageId,
            location,
            "<PropertyGroup><ServerGarbageCollection>false</ServerGarbageCollection></PropertyGroup>"
        );

        await BuildExecutableAsync(project, "-warnaserror");

        var expected = new Dictionary<string, string>(_Profile, StringComparer.Ordinal) { [ServerGc] = "false" };
        Assert.Equal(expected, await ReadProfileAsync(project, "net10.0"));
        // The built file shows only the last item, so check that the SDK did not add a second one.
        Assert.Equal(expected, await EvaluateProfileItemsAsync(project, project.ProjectFilePath));
    }

    // The Web SDK's own ServerGarbageCollection default beats the template with or without the profile. For an
    // option that the Web SDK leaves alone, the template wins.
    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public async Task should_keep_the_web_sdk_server_gc_precedence_when_the_template_sets_it(string optIn)
    {
        await using var project = await CreateExecutableAsync(
            fixture,
            "project-sdk",
            "Headless.NET.Sdk.Web",
            "net10.0",
            properties: $"""
            <IsTestProject>true</IsTestProject>
            <HeadlessMultiHostTestRuntime>{optIn}</HeadlessMultiHostTestRuntime>
            """
        );
        await File.WriteAllTextAsync(
            Path.Combine(project.RootDirectory, "runtimeconfig.template.json"),
            $$"""{ "configProperties": { "{{ServerGc}}": false, "{{HeapCount}}": 2 } }""",
            Encoding.UTF8,
            TestContext.Current.CancellationToken
        );

        await BuildExecutableAsync(project, "-warnaserror");

        var actual = await ReadProfileAsync(project, "net10.0");
        Assert.Equal("true", actual[ServerGc]);
        Assert.Equal("2", actual[HeapCount]);
    }

    [Fact]
    public async Task should_read_a_relative_template_path_when_the_build_starts_in_another_directory()
    {
        await using var project = await CreateExecutableAsync(
            fixture,
            "project-sdk",
            "Headless.NET.Sdk.Test",
            "net10.0",
            properties: $"{OptIn}<UserRuntimeConfig>custom.template.json</UserRuntimeConfig>"
        );
        // Commands run in the root directory, so a project below it sees another working directory.
        var nested = Directory.CreateDirectory(Path.Combine(project.RootDirectory, "nested")).FullName;
        var nestedProject = Path.Combine(nested, "Nested.csproj");
        File.Move(project.ProjectFilePath, nestedProject);
        await File.WriteAllTextAsync(
            Path.Combine(nested, "custom.template.json"),
            $$"""{ "configProperties": { "{{HeapCount}}": 2 } }""",
            Encoding.UTF8,
            TestContext.Current.CancellationToken
        );

        var options = await EvaluateProfileItemsAsync(project, nestedProject);

        // The template supplies the heap count, so the SDK adds only the other four.
        var expected = new Dictionary<string, string>(_Profile, StringComparer.Ordinal);
        expected.Remove(HeapCount);
        Assert.Equal(expected, options);
    }

    private async Task<ConsumerProject> CreateOverridingConsumerAsync(
        string consumptionMode,
        string packageId,
        string location,
        string content
    )
    {
        var inProject = string.Equals(location, "project", StringComparison.Ordinal);
        var project = await CreateExecutableAsync(
            fixture,
            consumptionMode,
            packageId,
            "net10.0",
            properties: $"<IsTestProject>true</IsTestProject>{OptIn}",
            items: inProject ? content : ""
        );

        if (!inProject)
        {
            await File.WriteAllTextAsync(
                Path.Combine(project.RootDirectory, location),
                location.EndsWith(".json", StringComparison.Ordinal) ? content : $"<Project>{content}</Project>",
                Encoding.UTF8,
                TestContext.Current.CancellationToken
            );
        }

        return project;
    }

    private static async Task<Dictionary<string, string>> EvaluateProfileItemsAsync(
        ConsumerProject project,
        string projectFilePath
    )
    {
        var result = await project.RunDotNetAsync(
            $"msbuild {Quote(projectFilePath)} -getItem:RuntimeHostConfigurationOption -nologo"
        );
        Assert.True(result.ExitCode == 0, result.Output);
        using var evaluation = JsonDocument.Parse(result.Output);

        // ToDictionary throws on a second item for the same option.
        return evaluation
            .RootElement.GetProperty("Items")
            .GetProperty("RuntimeHostConfigurationOption")
            .EnumerateArray()
            .Where(item => _Profile.ContainsKey(item.GetProperty("Identity").GetString()!))
            .ToDictionary(
                item => item.GetProperty("Identity").GetString()!,
                item => item.GetProperty("Value").GetString()!,
                StringComparer.Ordinal
            );
    }

    private static async Task<Dictionary<string, string>> ReadProfileAsync(
        ConsumerProject project,
        string targetFramework
    )
    {
        var path = Path.Combine(
            project.RootDirectory,
            "bin",
            "Debug",
            targetFramework,
            "ConsumerProject.runtimeconfig.json"
        );
        using var runtimeConfig = JsonDocument.Parse(
            await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)
        );

        return runtimeConfig
            .RootElement.GetProperty("runtimeOptions")
            .TryGetProperty("configProperties", out var options)
            ? options
                .EnumerateObject()
                .Where(option => _Profile.ContainsKey(option.Name))
                .ToDictionary(option => option.Name, option => option.Value.GetRawText(), StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
    }
}

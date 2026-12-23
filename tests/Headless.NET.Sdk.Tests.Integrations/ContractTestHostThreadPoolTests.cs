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

// The thread-pool spin default for test hosts, read from the runtimeconfig.json the .NET host loads. The
// evaluated items alone would not show which value wins when a consumer sets the option elsewhere.
public sealed class ContractTestHostThreadPoolTests(HeadlessSdkPackageFixture fixture) : ContractConsumerBehaviorTests
{
    private const string SpinLimitOption = "System.Threading.ThreadPool.UnfairSemaphoreSpinLimit";

    // Any executable produces a runtimeconfig.json, so the consumers need no test framework.
    private const string EntryPoint = "return 0;";

    [Theory]
    [InlineData("project-sdk", false)]
    [InlineData("project-sdk", true)]
    [InlineData("package-reference", false)]
    [InlineData("package-reference", true)]
    [InlineData("additional-sdk", false)]
    [InlineData("additional-sdk", true)]
    [InlineData("global-json", false)]
    [InlineData("global-json", true)]
    public async Task should_disable_idle_worker_spinning_when_project_is_a_test_host(
        string consumptionMode,
        bool multiTargeting
    )
    {
        var frameworks = multiTargeting ? new[] { "net8.0", "net10.0" } : ["net10.0"];
        await using var project = await CreateExecutableAsync(
            consumptionMode,
            "Headless.NET.Sdk.Test",
            string.Join(';', frameworks)
        );

        await BuildAsync(project);

        foreach (var framework in frameworks)
        {
            Assert.Equal("0", await ReadSpinLimitAsync(project, framework));
        }
    }

    [Theory]
    [InlineData("Headless.NET.Sdk")]
    [InlineData("Headless.NET.Sdk.Web")]
    public async Task should_disable_idle_worker_spinning_when_another_sdk_sets_is_test_project(string packageId)
    {
        await using var project = await CreateExecutableAsync(
            "project-sdk",
            packageId,
            "net10.0",
            properties: "<IsTestProject>true</IsTestProject>"
        );

        await BuildAsync(project);

        Assert.Equal("0", await ReadSpinLimitAsync(project, "net10.0"));
    }

    // Evaluated, not built: every satellite packs the same targets file, so one evaluated item shows that the
    // default reaches it, and a desktop project builds only on Windows.
    [Theory]
    [InlineData("Headless.NET.Sdk.Razor", "net10.0")]
    [InlineData("Headless.NET.Sdk.BlazorWebAssembly", "net10.0")]
    [InlineData("Headless.NET.Sdk.WindowsDesktop", "net10.0-windows")]
    public async Task should_evaluate_the_spin_limit_once_when_a_satellite_sets_is_test_project(
        string packageId,
        string targetFramework
    )
    {
        await using var project = await CreateExecutableAsync(
            "project-sdk",
            packageId,
            targetFramework,
            properties: "<IsTestProject>true</IsTestProject>"
        );

        Assert.Equal(["0"], await EvaluateSpinLimitItemsAsync(project));
    }

    [Fact]
    public async Task should_disable_idle_worker_spinning_when_target_framework_is_net11()
    {
        Assert.SkipUnless(TestRepository.ConsumerSdkMajor >= 11, "net11.0 consumers need the .NET 11 SDK.");

        await using var project = await CreateExecutableAsync("project-sdk", "Headless.NET.Sdk.Test", "net11.0");

        await BuildAsync(project);

        Assert.Equal("0", await ReadSpinLimitAsync(project, "net11.0"));
    }

    [Theory]
    [InlineData("Headless.NET.Sdk.Test", "", "spin-limit=0;")]
    [InlineData("Headless.NET.Sdk", "#:property IsTestProject=true", "spin-limit=0;")]
    [InlineData("Headless.NET.Sdk", "", "spin-limit=;")]
    public async Task should_pass_the_spin_limit_to_the_running_host_only_when_file_app_is_a_test_project(
        string packageId,
        string directive,
        string expectedOutput
    )
    {
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            includePackageReference: false
        );
        var appPath = Path.Combine(project.RootDirectory, "spin-limit-app.cs");
        await File.WriteAllTextAsync(
            appPath,
            $$"""
            #:sdk {{packageId}}@{{fixture.PackageVersion}}
            {{directive}}

            Console.WriteLine($"spin-limit={AppContext.GetData("{{SpinLimitOption}}")};");
            """,
            Encoding.UTF8,
            TestContext.Current.CancellationToken
        );

        var result = await project.RunDotNetAsync($"run --file {Quote(appPath)}");

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains(expectedOutput, result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("project-sdk", "Headless.NET.Sdk")]
    [InlineData("package-reference", "Headless.NET.Sdk")]
    [InlineData("project-sdk", "Headless.NET.Sdk.Web")]
    [InlineData("package-reference", "Headless.NET.Sdk.Web")]
    public async Task should_keep_the_dotnet_spin_default_when_project_is_not_a_test_project(
        string consumptionMode,
        string packageId
    )
    {
        await using var project = await CreateExecutableAsync(consumptionMode, packageId, "net10.0");

        await BuildAsync(project);

        Assert.Null(await ReadSpinLimitAsync(project, "net10.0"));
    }

    [Theory]
    [InlineData("project-sdk", "Headless.NET.Sdk", "")]
    [InlineData("project-sdk", "Headless.NET.Sdk.Test", "")]
    [InlineData("package-reference", "Headless.NET.Sdk.Test", "")]
    // A harness that also claims to be a test project is still a library other projects load.
    [InlineData("project-sdk", "Headless.NET.Sdk", "<IsTestProject>true</IsTestProject>")]
    public async Task should_keep_the_dotnet_spin_default_when_project_is_a_test_harness(
        string consumptionMode,
        string packageId,
        string properties
    )
    {
        await using var project = await CreateExecutableAsync(
            consumptionMode,
            packageId,
            "net10.0",
            // A harness is a library, which writes no runtimeconfig.json unless it asks for one.
            properties: $"""
            <OutputType>Library</OutputType>
            <IsTestHarnessProject>true</IsTestHarnessProject>
            <GenerateRuntimeConfigurationFiles>true</GenerateRuntimeConfigurationFiles>
            {properties}
            """
        );
        File.Delete(Path.Combine(project.RootDirectory, "Program.cs"));

        await BuildAsync(project);

        Assert.Null(await ReadSpinLimitAsync(project, "net10.0"));
    }

    [Theory]
    [InlineData("project-sdk", "project")]
    [InlineData("package-reference", "project")]
    [InlineData("project-sdk", "Directory.Build.props")]
    [InlineData("package-reference", "Directory.Build.props")]
    [InlineData("project-sdk", "Directory.Build.targets")]
    [InlineData("package-reference", "Directory.Build.targets")]
    [InlineData("project-sdk", "runtimeconfig.template.json")]
    [InlineData("package-reference", "runtimeconfig.template.json")]
    public async Task should_keep_the_consumer_spin_limit_when_the_consumer_sets_it(
        string consumptionMode,
        string location
    )
    {
        const string ConsumerItem = $"""
            <ItemGroup>
              <RuntimeHostConfigurationOption Include="{SpinLimitOption}" Value="35" />
            </ItemGroup>
            """;
        await using var project = await CreateExecutableAsync(
            consumptionMode,
            "Headless.NET.Sdk.Test",
            "net10.0",
            items: string.Equals(location, "project", StringComparison.Ordinal) ? ConsumerItem : ""
        );

        if (!string.Equals(location, "project", StringComparison.Ordinal))
        {
            var isTemplate = string.Equals(location, "runtimeconfig.template.json", StringComparison.Ordinal);
            await File.WriteAllTextAsync(
                Path.Combine(project.RootDirectory, location),
                isTemplate
                    ? $$"""{ "configProperties": { "{{SpinLimitOption}}": 35 } }"""
                    : $"<Project>{ConsumerItem}</Project>",
                Encoding.UTF8,
                TestContext.Current.CancellationToken
            );
        }

        await BuildAsync(project, "-warnaserror");

        Assert.Equal("35", await ReadSpinLimitAsync(project, "net10.0"));

        // Directory.Build.targets evaluates after every package's targets, so no package can see its item and
        // step aside; the .NET SDK writes the last value. Everywhere else the SDK must not add a second item.
        if (!string.Equals(location, "Directory.Build.targets", StringComparison.Ordinal))
        {
            string[] expected = string.Equals(location, "runtimeconfig.template.json", StringComparison.Ordinal)
                ? []
                : ["35"];
            Assert.Equal(expected, await EvaluateSpinLimitItemsAsync(project));
        }
    }

    private async Task<ConsumerProject> CreateExecutableAsync(
        string consumptionMode,
        string packageId,
        string targetFrameworks,
        string properties = "",
        string items = ""
    )
    {
        var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            includePackageReference: false
        );
        var microsoftSdk = packageId switch
        {
            "Headless.NET.Sdk.Web" => "Microsoft.NET.Sdk.Web",
            _ => "Microsoft.NET.Sdk",
        };
        var (sdk, header) = consumptionMode switch
        {
            "project-sdk" => ($"{packageId}/{fixture.PackageVersion}", ""),
            "global-json" => (packageId, ""),
            "additional-sdk" => (microsoftSdk, $"""<Sdk Name="{packageId}" Version="{fixture.PackageVersion}" />"""),
            "package-reference" => (
                microsoftSdk,
                $"""
                <ItemGroup>
                  <PackageReference Include="{packageId}" Version="{fixture.PackageVersion}" PrivateAssets="all" />
                </ItemGroup>
                """
            ),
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
              {items}
            </Project>
            """,
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Program.cs"] = EntryPoint }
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

        return project;
    }

    private static async Task BuildAsync(ConsumerProject project, string additionalArguments = "")
    {
        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} {additionalArguments} -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.True(result.ExitCode == 0, result.Output);
    }

    private static async Task<string?[]> EvaluateSpinLimitItemsAsync(ConsumerProject project)
    {
        var result = await project.RunDotNetAsync(
            $"msbuild {Quote(project.ProjectFilePath)} -getItem:RuntimeHostConfigurationOption -nologo"
        );
        Assert.True(result.ExitCode == 0, result.Output);
        using var evaluation = JsonDocument.Parse(result.Output);

        return
        [
            .. evaluation
                .RootElement.GetProperty("Items")
                .GetProperty("RuntimeHostConfigurationOption")
                .EnumerateArray()
                .Where(item => item.GetProperty("Identity").GetString() == SpinLimitOption)
                .Select(item => item.GetProperty("Value").GetString()),
        ];
    }

    private static async Task<string?> ReadSpinLimitAsync(ConsumerProject project, string targetFramework)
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

        return
            runtimeConfig.RootElement.GetProperty("runtimeOptions").TryGetProperty("configProperties", out var options)
            && options.TryGetProperty(SpinLimitOption, out var value)
            ? value.GetRawText()
            : null;
    }
}

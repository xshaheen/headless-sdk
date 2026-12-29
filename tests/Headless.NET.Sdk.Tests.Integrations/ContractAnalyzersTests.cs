using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Xml.Linq;
using Xunit;
using static Headless.NET.Sdk.Tests.Integrations.DotNetCommand;

namespace Headless.NET.Sdk.Tests.Integrations;

public sealed class ContractAnalyzersTests(HeadlessSdkPackageFixture fixture) : ContractConsumerBehaviorTests
{
    [Fact]
    public async Task should_restore_all_mandatory_analyzers_and_report_banned_symbols()
    {
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            targetFramework: "net10.0",
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["BannedApiConsumer.cs"] =
                    "namespace ConsumerProject; public static class BannedApiConsumer { public static System.DateTime Value => System.DateTime.Now; public static System.Collections.ArrayList Values => new(); public static System.Reflection.Assembly? Find() => System.Reflection.Assembly.GetAssembly(typeof(BannedApiConsumer)); }",
            }
        );

        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains("RS0030", result.Output, StringComparison.Ordinal);
        Assert.Contains("List<T>", result.Output, StringComparison.Ordinal);
        Assert.Contains("Type.Assembly", result.Output, StringComparison.Ordinal);

        var assets = await File.ReadAllTextAsync(project.ProjectAssetsPath, TestContext.Current.CancellationToken);
        foreach (var analyzerPackage in HeadlessSdkPackageFixture.MandatoryAnalyzerPackageIds)
        {
            Assert.Contains($"\"{analyzerPackage}/", assets, StringComparison.Ordinal);
        }

        string[] droppedPackages = ["Roslynator.Analyzers", "Roslynator.Formatting.Analyzers", "ReflectionAnalyzers"];
        foreach (var droppedPackage in droppedPackages)
        {
            Assert.DoesNotContain($"\"{droppedPackage}/", assets, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task should_report_bcl_guard_clause_helpers_unless_the_guard_list_is_disabled(bool disableGuardList)
    {
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            targetFramework: "net10.0",
            extraProperties: disableGuardList
                ? new Dictionary<string, string>(StringComparer.Ordinal) { ["BannedGuardClauseSymbols"] = "false" }
                : null,
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["GuardClauseConsumer.cs"] = """
                namespace ConsumerProject;

                public static class GuardClauseConsumer
                {
                    public static void Check(object value, string text, int count, System.Type owner)
                    {
                        System.ArgumentNullException.ThrowIfNull(value);
                        System.ArgumentException.ThrowIfNullOrWhiteSpace(text);
                        System.ArgumentOutOfRangeException.ThrowIfNegative(count);
                        System.ObjectDisposedException.ThrowIf(count == 0, owner);
                    }
                }
                """,
            }
        );

        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.True(result.ExitCode == 0, result.Output);
        string[] bannedSymbols =
        [
            "ArgumentNullException.ThrowIfNull(object?, string?)",
            "ArgumentException.ThrowIfNullOrWhiteSpace(string?, string?)",
            "ArgumentOutOfRangeException.ThrowIfNegative<T>(T, string?)",
            "ObjectDisposedException.ThrowIf(bool, Type)",
        ];

        foreach (var symbol in bannedSymbols)
        {
            Assert.Equal(
                !disableGuardList,
                result.Output.Contains($"The symbol '{symbol}' is banned", StringComparison.Ordinal)
            );
        }
    }

    [Fact]
    public async Task should_not_report_banned_symbols_in_generated_code()
    {
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            targetFramework: "net10.0",
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                // Source generators such as configuration binding emit these guards; the consumer cannot change them.
                ["Generated.g.cs"] = """
                // <auto-generated/>
                namespace ConsumerProject;

                internal static class GeneratedGuard
                {
                    public static void Check(object value) => System.ArgumentNullException.ThrowIfNull(value);
                }
                """,
                ["HandWritten.cs"] = """
                namespace ConsumerProject;

                public static class HandWrittenGuard
                {
                    public static void Check(object value) => System.ArgumentNullException.ThrowIfNull(value);
                }
                """,
            }
        );

        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains("HandWritten.cs", BannedLines(result.Output), StringComparison.Ordinal);
        Assert.DoesNotContain("Generated.g.cs", BannedLines(result.Output), StringComparison.Ordinal);

        static string BannedLines(string output) =>
            string.Join('\n', output.Split('\n').Where(line => line.Contains("RS0030", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("IncludeDefaultBannedSymbols", "false", false, true, true, false)]
    [InlineData("IncludeDefaultBannedSymbols", "false", false, true, true, true)]
    [InlineData("BannedNewtonsoftJsonSymbols", "false", true, false, true, false)]
    [InlineData("BannedNewtonsoftJsonSymbols", "false", true, false, true, true)]
    [InlineData("BannedGuardClauseSymbols", "false", true, true, false, false)]
    [InlineData("BannedGuardClauseSymbols", "false", true, true, false, true)]
    [InlineData("DisableSupportBannedSymbols", "true", false, false, false, false)]
    [InlineData("DisableSupportBannedSymbols", "true", false, false, false, true)]
    public async Task should_honor_banned_symbol_opt_outs_in_package_and_sdk_consumption(
        string propertyName,
        string propertyValue,
        bool expectDefaultSymbols,
        bool expectNewtonsoftSymbols,
        bool expectGuardClauseSymbols,
        bool useSdkConsumption
    )
    {
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: useSdkConsumption ? $"Headless.NET.Sdk/{fixture.PackageVersion}" : "Microsoft.NET.Sdk",
            targetFramework: "net10.0",
            includePackageReference: !useSdkConsumption,
            extraProperties: new Dictionary<string, string>(StringComparer.Ordinal) { [propertyName] = propertyValue }
        );

        var properties = await project.EvaluateHeadlessPropertiesAsync();
        var additionalFiles = properties["AdditionalFiles"].Split('|', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(
            expectDefaultSymbols,
            additionalFiles.Any(path => path.EndsWith("BannedSymbols.txt", StringComparison.OrdinalIgnoreCase))
        );
        Assert.Equal(
            expectNewtonsoftSymbols,
            additionalFiles.Any(path =>
                path.EndsWith("BannedSymbols.NewtonsoftJson.txt", StringComparison.OrdinalIgnoreCase)
            )
        );
        Assert.Equal(
            expectGuardClauseSymbols,
            additionalFiles.Any(path =>
                path.EndsWith("BannedSymbols.GuardClauses.txt", StringComparison.OrdinalIgnoreCase)
            )
        );
        // CA1510-CA1513 recommend the banned helpers, so their overlay follows the guard-clause list.
        Assert.Equal(
            expectGuardClauseSymbols,
            properties["EditorConfigFiles"]
                .Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Any(path =>
                    path.EndsWith("Headless.NET.Sdk.GuardClauses.editorconfig", StringComparison.OrdinalIgnoreCase)
                )
        );
        Assert.Contains(
            "Microsoft.CodeAnalysis.BannedApiAnalyzers",
            properties["PackageReferences"],
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData("project-sdk", "-p:ContinuousIntegrationBuild=true")]
    [InlineData("project-sdk", "-c Release")]
    [InlineData("package-reference", "-p:ContinuousIntegrationBuild=true")]
    [InlineData("package-reference", "-c Release")]
    [InlineData("additional-sdk", "-p:ContinuousIntegrationBuild=true")]
    [InlineData("additional-sdk", "-c Release")]
    public async Task should_apply_the_warning_gate_to_every_project_except_a_benchmarkdotnet_runner(
        string consumptionMode,
        string gate
    )
    {
        await using var runner = await CreateBenchmarkRunnerAsync(consumptionMode, isRunner: true);
        await using var ordinary = await CreateBenchmarkRunnerAsync(consumptionMode, isRunner: false);

        var runnerBuild = await BuildAsync(runner, gate);
        var ordinaryBuild = await BuildAsync(ordinary, gate);

        // Compiler and MSBuild warnings stay warnings in the generated runner, and analyzers stay off.
        Assert.True(runnerBuild.ExitCode == 0, runnerBuild.Output);
        Assert.Contains("warning CS1030", runnerBuild.Output, StringComparison.Ordinal);
        Assert.Contains("warning PROBE001", runnerBuild.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("EPC13", runnerBuild.Output, StringComparison.Ordinal);

        // Ordinary projects escalate compiler and analyzer warnings while leaving MSBuild warnings alone.
        Assert.NotEqual(0, ordinaryBuild.ExitCode);
        Assert.Contains("error EPC13", ordinaryBuild.Output, StringComparison.Ordinal);
        Assert.Contains("error CS1030", ordinaryBuild.Output, StringComparison.Ordinal);
        Assert.Contains("warning PROBE001", ordinaryBuild.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-p:HeadlessWriteAnalyzerErrorLog=true")]
    public async Task should_keep_analyzers_off_in_a_benchmarkdotnet_runner_when_building_locally(string arguments)
    {
        await using var runner = await CreateBenchmarkRunnerAsync("project-sdk", isRunner: true);
        await using var ordinary = await CreateBenchmarkRunnerAsync("project-sdk", isRunner: false);

        var runnerBuild = await BuildAsync(runner, arguments);
        var ordinaryBuild = await BuildAsync(ordinary, arguments);

        Assert.True(runnerBuild.ExitCode == 0, runnerBuild.Output);
        Assert.DoesNotContain("EPC13", runnerBuild.Output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(runner.RootDirectory, "analyzers.sarif", SearchOption.AllDirectories));
        Assert.True(ordinaryBuild.ExitCode == 0, ordinaryBuild.Output);
        Assert.Contains("warning EPC13", ordinaryBuild.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task should_keep_analyzers_off_in_a_benchmarkdotnet_runner_when_the_analyzer_scope_lists_its_name()
    {
        await using var runner = await CreateBenchmarkRunnerAsync("project-sdk", isRunner: true);
        var scopePath = Path.Combine(runner.RootDirectory, "analyze-projects.txt");
        await File.WriteAllTextAsync(
            scopePath,
            Path.GetFileNameWithoutExtension(runner.ProjectFilePath),
            TestContext.Current.CancellationToken
        );

        var build = await BuildAsync(runner, $"-p:HeadlessAnalyzeProjectsFile={Quote(scopePath)}");

        Assert.True(build.ExitCode == 0, build.Output);
        Assert.DoesNotContain("EPC13", build.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task should_leave_warnings_alone_in_a_benchmarkdotnet_runner_when_it_writes_only_one_warning_property()
    {
        // BenchmarkDotNet 0.16 writes TargetFrameworks and leaves CodeAnalysisTreatWarningsAsErrors unset.
        await using var runner = await CreateBenchmarkRunnerAsync(
            "project-sdk",
            isRunner: true,
            targetFrameworks: "net9.0;net10.0",
            warningProperty: "<MSBuildTreatWarningsAsErrors>false</MSBuildTreatWarningsAsErrors>"
        );

        var build = await BuildAsync(runner, "-p:ContinuousIntegrationBuild=true");
        var evaluated = await EvaluatePropertyAsync(
            runner,
            "CodeAnalysisTreatWarningsAsErrors",
            "-p:TargetFramework=net10.0 -p:ContinuousIntegrationBuild=true"
        );

        Assert.True(build.ExitCode == 0, build.Output);
        Assert.DoesNotContain("EPC13", build.Output, StringComparison.Ordinal);
        Assert.Equal("false", evaluated);
    }

    [Theory]
    [InlineData("project-sdk")]
    [InlineData("package-reference")]
    [InlineData("additional-sdk")]
    public async Task should_keep_a_benchmarkdotnet_runner_on_its_own_runtime_when_a_newer_one_is_installed(
        string consumptionMode
    )
    {
        await using var runner = await CreateBenchmarkRunnerAsync(consumptionMode, isRunner: true);
        await using var ordinary = await CreateBenchmarkRunnerAsync(consumptionMode, isRunner: false);

        var runnerBuild = await BuildAsync(runner, "");
        var ordinaryBuild = await BuildAsync(ordinary, "");

        Assert.True(runnerBuild.ExitCode == 0, runnerBuild.Output);
        Assert.True(ordinaryBuild.ExitCode == 0, ordinaryBuild.Output);
        // A runner that rolls forward to another major version measures the wrong runtime.
        Assert.DoesNotContain("rollForward", await ReadRuntimeConfigAsync(runner), StringComparison.Ordinal);
        Assert.Contains("rollForward", await ReadRuntimeConfigAsync(ordinary), StringComparison.Ordinal);
    }

    [Fact]
    public async Task should_keep_the_analyzer_infrastructure_choice_of_a_benchmarkdotnet_runner()
    {
        const string AnalyzersOff = "<EnableNETAnalyzers>false</EnableNETAnalyzers>";
        await using var runner = await CreateBenchmarkRunnerAsync(
            "project-sdk",
            isRunner: true,
            warningProperty: AnalyzersOff
        );
        await using var ordinary = await CreateBenchmarkRunnerAsync(
            "project-sdk",
            isRunner: false,
            warningProperty: AnalyzersOff
        );

        Assert.Equal("false", await EvaluatePropertyAsync(runner, "EnableNETAnalyzers", ""));
        Assert.Equal("true", await EvaluatePropertyAsync(ordinary, "EnableNETAnalyzers", ""));
    }

    [Fact]
    public async Task should_keep_the_warning_gate_when_a_project_claims_to_be_generated()
    {
        await using var project = await CreateBenchmarkRunnerAsync(
            "project-sdk",
            isRunner: false,
            warningProperty: "<_HeadlessIsGeneratedProject>true</_HeadlessIsGeneratedProject>"
        );

        var gate = await EvaluatePropertyAsync(
            project,
            "CodeAnalysisTreatWarningsAsErrors",
            "-p:ContinuousIntegrationBuild=true"
        );

        Assert.Equal("true", gate);
    }

    private static Task<string> ReadRuntimeConfigAsync(ConsumerProject project)
    {
        var path = Assert.Single(
            Directory.GetFiles(
                Path.Combine(project.RootDirectory, "bin"),
                "*.runtimeconfig.json",
                SearchOption.AllDirectories
            )
        );

        return File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
    }

    private static async Task<string> EvaluatePropertyAsync(ConsumerProject project, string property, string arguments)
    {
        var result = await project.RunDotNetAsync(
            $"msbuild {Quote(project.ProjectFilePath)} -getProperty:{property} {arguments} -nologo"
        );
        Assert.True(result.ExitCode == 0, result.Output);

        return result.Output.Trim();
    }

    // By default the settings are the ones BenchmarkDotNet 0.15.8 writes; it leaves MSBuildTreatWarningsAsErrors unset.
    private async Task<ConsumerProject> CreateBenchmarkRunnerAsync(
        string consumptionMode,
        bool isRunner,
        string targetFrameworks = "net10.0",
        string warningProperty = "<CodeAnalysisTreatWarningsAsErrors>false</CodeAnalysisTreatWarningsAsErrors>"
    )
    {
        var startupObject = isRunner
            ? "<StartupObject>BenchmarkDotNet.Autogenerated.UniqueProgramName</StartupObject>"
            : "";
        var project = await CreateExecutableAsync(
            fixture,
            consumptionMode,
            "Headless.NET.Sdk",
            targetFrameworks,
            $"""
            <TreatWarningsAsErrors>False</TreatWarningsAsErrors>
            {warningProperty}
            <RunAnalyzers>false</RunAnalyzers>
            {startupObject}
            """,
            """
            <Target Name="ReportProbe" BeforeTargets="CoreCompile">
              <Warning Code="PROBE001" Text="An MSBuild warning" />
            </Target>
            """
        );
        await File.WriteAllTextAsync(
            Path.Combine(project.RootDirectory, "Program.cs"),
            """
            // <auto-generated />
            #warning A compiler warning
            namespace BenchmarkDotNet.Autogenerated
            {
                public class UniqueProgramName
                {
                    public static int Main()
                    {
                        RunAsync();
                        return 0;
                    }

                    private static async global::System.Threading.Tasks.Task RunAsync()
                    {
                        await global::System.Threading.Tasks.Task.Yield();
                    }
                }
            }
            """,
            TestContext.Current.CancellationToken
        );

        return project;
    }

    private static Task<DotNetCommandResult> BuildAsync(ConsumerProject project, string arguments) =>
        project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} {arguments} -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

    [Fact]
    public async Task should_reassert_mandatory_analyzers_after_consumer_override_attempts()
    {
        var baseDependencies = ReadPackageDependencyVersions(fixture.PackagePath);
        var meziantouVersion = baseDependencies["Meziantou.Analyzer"];
        var asyncFixerVersion = baseDependencies["AsyncFixer"];
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: "net10.0",
            includePackageReference: false,
            extraProperties: new Dictionary<string, string>(StringComparer.Ordinal) { ["RunAnalyzers"] = "false" },
            extraPackageReferences: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Meziantou.Analyzer"] = meziantouVersion,
                ["AsyncFixer"] = asyncFixerVersion,
            },
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["BannedApiConsumer.cs"] =
                    "namespace ConsumerProject; public static class BannedApiConsumer { public static System.DateTime Value => System.DateTime.Now; }",
            }
        );
        await UpdateProjectAsync(project, root =>
        {
            var references = root.Descendants("PackageReference").ToArray();
            var meziantou = references.Single(element => element.Attribute("Include")?.Value == "Meziantou.Analyzer");
            meziantou.SetAttributeValue("ExcludeAssets", "all");

            var asyncFixer = references.Single(element => element.Attribute("Include")?.Value == "AsyncFixer");
            asyncFixer.ReplaceWith(new XElement("PackageReference", new XAttribute("Remove", "AsyncFixer")));

            var propertyTarget = root.Elements("Target")
                .Single(element => element.Attribute("Name")?.Value == "WriteHeadlessProperties");
            propertyTarget.AddBeforeSelf(
                new XElement(
                    "ItemGroup",
                    new XElement("EditorConfigFiles", new XAttribute("Remove", "@(EditorConfigFiles)"))
                )
            );
        });

        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );
        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains("RS0030", result.Output, StringComparison.Ordinal);

        var properties = await project.EvaluateHeadlessPropertiesAsync();
        var editorConfigs = properties["EditorConfigFiles"].Split('|', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(
            1,
            editorConfigs.Count(path =>
                path.EndsWith("Headless.NET.Sdk.Analyzers.editorconfig", StringComparison.OrdinalIgnoreCase)
            )
        );

        using var assets = JsonDocument.Parse(
            await File.ReadAllTextAsync(project.ProjectAssetsPath, TestContext.Current.CancellationToken)
        );
        var framework = assets
            .RootElement.GetProperty("project")
            .GetProperty("frameworks")
            .EnumerateObject()
            .Single()
            .Value;
        var target = assets.RootElement.GetProperty("targets").EnumerateObject().Single().Value;
        var libraries = assets.RootElement.GetProperty("libraries");
        AssertAnalyzerDependencyInAssets(framework, target, libraries, "Meziantou.Analyzer", meziantouVersion);
        AssertAnalyzerDependencyInAssets(framework, target, libraries, "AsyncFixer", asyncFixerVersion);
    }

    [Fact]
    public async Task should_not_reference_meziantou_analyzer_from_its_own_package_project()
    {
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: "net10.0",
            includePackageReference: false,
            extraProperties: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["PackageId"] = "Meziantou.Analyzer",
            }
        );

        var restore = await project.RunDotNetAsync(
            $"restore {Quote(project.ProjectFilePath)} -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.True(restore.ExitCode == 0, restore.Output);
        var properties = await project.EvaluateHeadlessPropertiesAsync();
        var packageReferences = properties["PackageReferences"].Split('|', StringSplitOptions.RemoveEmptyEntries);
        Assert.DoesNotContain("Meziantou.Analyzer", packageReferences, StringComparer.Ordinal);

        var assets = await File.ReadAllTextAsync(project.ProjectAssetsPath, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("\"Meziantou.Analyzer/", assets, StringComparison.Ordinal);
        foreach (
            var analyzerPackage in HeadlessSdkPackageFixture.MandatoryAnalyzerPackageIds.Where(package =>
                package != "Meziantou.Analyzer"
            )
        )
        {
            Assert.Contains($"\"{analyzerPackage}/", assets, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task should_honor_final_implicit_usings_false_value()
    {
        const string JsonConsumer =
            "namespace ConsumerProject; public static class JsonConsumer { public static string Serialize(object value) => JsonSerializer.Serialize(value); }";

        await using var defaultProject = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: "net10.0",
            includePackageReference: false,
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["JsonConsumer.cs"] = JsonConsumer,
            }
        );
        var defaultResult = await defaultProject.RunDotNetAsync(
            $"build {Quote(defaultProject.ProjectFilePath)} -p:RestoreConfigFile={Quote(defaultProject.NuGetConfigPath)}"
        );
        Assert.True(defaultResult.ExitCode == 0, defaultResult.Output);

        await using var disabledProject = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: "net10.0",
            includePackageReference: false,
            extraProperties: new Dictionary<string, string>(StringComparer.Ordinal) { ["ImplicitUsings"] = "false" },
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["JsonConsumer.cs"] = JsonConsumer,
            }
        );
        var disabledResult = await disabledProject.RunDotNetAsync(
            $"build {Quote(disabledProject.ProjectFilePath)} -p:RestoreConfigFile={Quote(disabledProject.NuGetConfigPath)}"
        );

        Assert.NotEqual(0, disabledResult.ExitCode);
        Assert.Contains("CS0103", disabledResult.Output, StringComparison.Ordinal);
        Assert.Contains("JsonSerializer", disabledResult.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task should_write_sarif_analyzer_error_log_only_when_opted_in_across_consumption_modes(
        bool useProjectSdk
    )
    {
        const string Source =
            "namespace ConsumerProject; public static class SarifConsumer { public static System.DateTime Now => System.DateTime.Now; }";

        await using var defaultProject = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: useProjectSdk ? $"Headless.NET.Sdk/{fixture.PackageVersion}" : "Microsoft.NET.Sdk",
            targetFramework: "net10.0",
            includePackageReference: !useProjectSdk,
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal) { ["SarifConsumer.cs"] = Source }
        );

        var defaultBuild = await defaultProject.RunDotNetAsync(
            $"build {Quote(defaultProject.ProjectFilePath)} -p:RestoreConfigFile={Quote(defaultProject.NuGetConfigPath)}"
        );
        Assert.True(defaultBuild.ExitCode == 0, defaultBuild.Output);
        Assert.Empty(Directory.GetFiles(defaultProject.RootDirectory, "analyzers.sarif", SearchOption.AllDirectories));

        var optedInBuild = await defaultProject.RunDotNetAsync(
            $"build {Quote(defaultProject.ProjectFilePath)} --no-incremental -p:HeadlessWriteAnalyzerErrorLog=true -p:RestoreConfigFile={Quote(defaultProject.NuGetConfigPath)}"
        );
        Assert.True(optedInBuild.ExitCode == 0, optedInBuild.Output);

        var sarifFiles = Directory.GetFiles(
            defaultProject.RootDirectory,
            "analyzers.sarif",
            SearchOption.AllDirectories
        );
        var sarifPath = Assert.Single(sarifFiles);
        using var document = JsonDocument.Parse(
            await File.ReadAllTextAsync(sarifPath, TestContext.Current.CancellationToken)
        );
        Assert.Equal("2.1.0", document.RootElement.GetProperty("version").GetString());
        var rules = document
            .RootElement.GetProperty("runs")[0]
            .GetProperty("results")
            .EnumerateArray()
            .Select(result => result.GetProperty("ruleId").GetString())
            .ToArray();
        Assert.Contains("RS0030", rules, StringComparer.Ordinal);
    }

    [Fact]
    public async Task should_preserve_explicit_error_log_and_emit_per_tfm_sarif_when_multi_targeting()
    {
        const string Source =
            "namespace ConsumerProject; public static class MultiTargetSarifConsumer { public static System.DateTime Now => System.DateTime.Now; }";

        await using var multiTarget = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: null,
            includePackageReference: false,
            extraProperties: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["TargetFrameworks"] = "net9.0;net10.0",
                ["HeadlessWriteAnalyzerErrorLog"] = "true",
            },
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["MultiTargetSarifConsumer.cs"] = Source,
            }
        );

        var multiBuild = await multiTarget.RunDotNetAsync(
            $"build {Quote(multiTarget.ProjectFilePath)} --no-incremental -p:RestoreConfigFile={Quote(multiTarget.NuGetConfigPath)}"
        );
        Assert.True(multiBuild.ExitCode == 0, multiBuild.Output);
        var multiSarifs = Directory.GetFiles(multiTarget.RootDirectory, "analyzers.sarif", SearchOption.AllDirectories);
        Assert.Equal(2, multiSarifs.Length);

        var customLog = Path.Combine(multiTarget.RootDirectory, "custom.sarif");
        await using var explicitLogProject = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: "net10.0",
            includePackageReference: false,
            extraProperties: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["HeadlessWriteAnalyzerErrorLog"] = "true",
                ["ErrorLog"] = $"{customLog},version=2.1",
            },
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ExplicitSarifConsumer.cs"] = Source,
            }
        );

        var explicitBuild = await explicitLogProject.RunDotNetAsync(
            $"build {Quote(explicitLogProject.ProjectFilePath)} --no-incremental -p:RestoreConfigFile={Quote(explicitLogProject.NuGetConfigPath)}"
        );
        Assert.True(explicitBuild.ExitCode == 0, explicitBuild.Output);
        Assert.True(File.Exists(customLog));
        Assert.Empty(
            Directory.GetFiles(explicitLogProject.RootDirectory, "analyzers.sarif", SearchOption.AllDirectories)
        );
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task should_scope_analyzers_and_sarif_to_listed_projects_across_consumption_modes(bool useProjectSdk)
    {
        var sdk = useProjectSdk ? $"Headless.NET.Sdk/{fixture.PackageVersion}" : "Microsoft.NET.Sdk";
        var dependencyPackageRef = useProjectSdk
            ? string.Empty
            : $"""
                  <ItemGroup>
                    <PackageReference Include="Headless.NET.Sdk" Version="{fixture.PackageVersion}" PrivateAssets="all" />
                  </ItemGroup>
                """;
        var dependencyCsproj = $"""
            <Project Sdk="{sdk}">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
              </PropertyGroup>
            {dependencyPackageRef}
            </Project>
            """;

        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: sdk,
            targetFramework: "net10.0",
            includePackageReference: !useProjectSdk,
            extraProperties: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["DefaultItemExcludes"] = "$(DefaultItemExcludes);DependencyLib/**",
            },
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ConsumerUsage.cs"] =
                    "namespace ConsumerProject; public static class ConsumerUsage { public static System.DateTime Now => DependencyLib.DepClock.Now; }",
                ["DependencyLib/DependencyLib.csproj"] = dependencyCsproj,
                ["DependencyLib/DepClock.cs"] =
                    "namespace DependencyLib; public static class DepClock { public static System.DateTime Now => System.DateTime.Now; }",
            }
        );

        await UpdateProjectAsync(project, root =>
            root.Add(
                new XElement(
                    "ItemGroup",
                    new XElement("ProjectReference", new XAttribute("Include", "DependencyLib/DependencyLib.csproj"))
                )
            )
        );

        // Listing only ConsumerProject skips analyzers and SARIF on DependencyLib (which calls DateTime.Now)
        // even under ContinuousIntegrationBuild=true, while still analyzing ConsumerProject and writing its SARIF.
        var scopeConsumerOnly = Path.Combine(project.RootDirectory, "scope-consumer.txt");
        await File.WriteAllTextAsync(scopeConsumerOnly, "ConsumerProject\n", TestContext.Current.CancellationToken);

        var scopedConsumerBuild = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental -p:ContinuousIntegrationBuild=true -p:HeadlessAnalyzeProjectsFile={Quote(scopeConsumerOnly)} -p:HeadlessWriteAnalyzerErrorLog=true -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );
        Assert.True(scopedConsumerBuild.ExitCode == 0, scopedConsumerBuild.Output);
        Assert.DoesNotContain("RS0030", scopedConsumerBuild.Output, StringComparison.Ordinal);

        var consumerSarifs = Directory.GetFiles(project.RootDirectory, "analyzers.sarif", SearchOption.AllDirectories);
        var consumerSarif = Assert.Single(consumerSarifs);
        Assert.DoesNotContain("DependencyLib", consumerSarif, StringComparison.Ordinal);

        // Listing only DependencyLib analyzes it under CI warnings-as-errors, failing on RS0030 and writing its SARIF.
        var scopeDepOnly = Path.Combine(project.RootDirectory, "scope-dep.txt");
        await File.WriteAllTextAsync(scopeDepOnly, "DependencyLib\n", TestContext.Current.CancellationToken);
        File.Delete(consumerSarif);

        var scopedDepBuild = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental -p:ContinuousIntegrationBuild=true -p:HeadlessAnalyzeProjectsFile={Quote(scopeDepOnly)} -p:HeadlessWriteAnalyzerErrorLog=true -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );
        Assert.NotEqual(0, scopedDepBuild.ExitCode);
        Assert.Contains("RS0030", scopedDepBuild.Output, StringComparison.Ordinal);

        var depSarifs = Directory.GetFiles(project.RootDirectory, "analyzers.sarif", SearchOption.AllDirectories);
        var depSarif = Assert.Single(depSarifs);
        Assert.Contains("DependencyLib", depSarif, StringComparison.Ordinal);
    }

    [Fact]
    public async Task should_scope_multi_targeted_projects_and_ignore_missing_analyzer_scope_file()
    {
        const string Source =
            "namespace ConsumerProject; public static class MultiScopeConsumer { public static System.DateTime Now => System.DateTime.Now; }";

        await using var multiTarget = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: null,
            includePackageReference: false,
            extraProperties: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["TargetFrameworks"] = "net9.0;net10.0",
            },
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["MultiScopeConsumer.cs"] = Source,
            }
        );

        var otherOnlyScope = Path.Combine(multiTarget.RootDirectory, "scope-other.txt");
        await File.WriteAllTextAsync(otherOnlyScope, "SomeOtherProject\n", TestContext.Current.CancellationToken);

        var skippedBuild = await multiTarget.RunDotNetAsync(
            $"build {Quote(multiTarget.ProjectFilePath)} --no-incremental -p:ContinuousIntegrationBuild=true -p:HeadlessAnalyzeProjectsFile={Quote(otherOnlyScope)} -p:HeadlessWriteAnalyzerErrorLog=true -p:RestoreConfigFile={Quote(multiTarget.NuGetConfigPath)}"
        );
        Assert.True(skippedBuild.ExitCode == 0, skippedBuild.Output);
        Assert.DoesNotContain("RS0030", skippedBuild.Output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(multiTarget.RootDirectory, "analyzers.sarif", SearchOption.AllDirectories));

        // A missing scope file is a no-op so mandatory analyzers still run across both target frameworks.
        var missingScope = Path.Combine(multiTarget.RootDirectory, "does-not-exist.txt");
        var fallbackBuild = await multiTarget.RunDotNetAsync(
            $"build {Quote(multiTarget.ProjectFilePath)} --no-incremental -p:HeadlessAnalyzeProjectsFile={Quote(missingScope)} -p:HeadlessWriteAnalyzerErrorLog=true -p:RestoreConfigFile={Quote(multiTarget.NuGetConfigPath)}"
        );
        Assert.True(fallbackBuild.ExitCode == 0, fallbackBuild.Output);
        Assert.Contains("RS0030", fallbackBuild.Output, StringComparison.Ordinal);
        Assert.Equal(
            2,
            Directory.GetFiles(multiTarget.RootDirectory, "analyzers.sarif", SearchOption.AllDirectories).Length
        );
    }

    [Fact]
    public async Task should_detect_kept_defect_classes_without_duplicate_diagnostics_when_building_library()
    {
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk/{fixture.PackageVersion}",
            targetFramework: "net10.0",
            includePackageReference: false,
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["DefectSamples.cs"] = """
                using System;
                using System.Collections.Generic;
                using System.IO;
                using System.Threading;
                using System.Threading.Tasks;

                namespace ConsumerProject;

                public interface BadInterfaceName
                {
                    void Run();
                }

                public sealed class Publisher
                {
                    public event EventHandler? Changed;
                    public void Raise() => Changed?.Invoke(this, EventArgs.Empty);
                }

                public readonly struct Result<T>
                {
                    public T Value { get; init; }
                }

                public sealed class DefectSamples
                {
                    [ThreadStatic]
                    private int _instanceThreadStatic;

                    private static readonly object _gate = new();

                    private static Task ConsumeAsync(Stream stream) => stream.ReadAsync(new byte[4], 0, 4);
                    private static Task<bool> TryCommitAsync() => Task.FromResult(true);
                    private static Task<Result<int>> TryPersistAsync() => Task.FromResult(new Result<int>());

                    // CA2000: local disposable leak stays active in production libraries.
                    public static int LeakLocalStream(string path)
                    {
                        var stream = File.OpenRead(path);
                        return stream.ReadByte();
                    }

                    // CA2025: disposable passed into task returned outside the using block (MA0100 misses this; AsyncFixer04 is disabled).
                    public static Task PassDisposableOutsideUsing()
                    {
                        Task pending;
                        using (var stream = new MemoryStream())
                        {
                            pending = ConsumeAsync(stream);
                        }

                        return pending;
                    }

                    // MA0100: instance method called on using variable in return statement (CA2025 misses this; AsyncFixer04 is disabled).
                    public static Task<int> ReturnMemberTaskInsideUsing()
                    {
                        using var stream = new MemoryStream();
                        return stream.ReadAsync(new byte[4], 0, 4);
                    }

                    // VSTHRD101: async void lambda attached to an event handler (MA0147 skips event assignments).
                    public static void AttachAsyncVoidEventHandler(Publisher publisher)
                    {
                        publisher.Changed += async (_, _) => await Task.Yield();
                    }

                    // AsyncFixer05: nested Task<Task>.
                    public static async Task AwaitNestedTaskAsync()
                    {
                        Task pending = Task.FromResult(TryCommitAsync());
                        await pending;
                    }

                    // AsyncFixer06: Func<Task> silently discards Task<bool> return value.
                    public static async Task DiscardTaskResultInDelegateAsync()
                    {
                        Func<Task> commit = () => TryCommitAsync();
                        await commit();
                    }

                    // EPC12: logging only ex.Message drops stack trace and inner exception.
                    public static string ObserveOnlyExceptionMessage()
                    {
                        try
                        {
                            return "ok";
                        }
                        catch (Exception ex)
                        {
                            return ex.Message;
                        }
                    }

                    // EPC13: unobserved Result<T> from an awaited task.
                    public static async Task IgnoreAwaitedResultAsync()
                    {
                        await TryPersistAsync();
                    }

                    // ERP022: swallowed generic catch block.
                    public int SwallowGenericException()
                    {
                        try
                        {
                            return _instanceThreadStatic;
                        }
                        catch
                        {
                            return 0;
                        }
                    }

                    // MT1012: Monitor.Enter without guaranteed Monitor.Exit in finally.
                    public static void AcquireMonitorWithoutFinally()
                    {
                        Monitor.Enter(_gate);
                        Monitor.Exit(_gate);
                    }

                    // MA0079: IAsyncEnumerable enumeration missing WithCancellation(ct).
                    public static async Task EnumerateWithoutCancellationAsync(
                        IAsyncEnumerable<int> items,
                        CancellationToken ct
                    )
                    {
                        await foreach (var item in items)
                        {
                            await Task.Delay(item, ct);
                        }
                    }
                }
                """,
            }
        );

        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        // MT1012/MT1013 are errors by default, so the build fails while emitting every analyzer diagnostic.
        Assert.NotEqual(0, result.ExitCode);
        Assert.DoesNotContain("error CS", result.Output, StringComparison.Ordinal);

        string[] expectedDiagnostics =
        [
            "CA2000",
            "CA2025",
            "CA2259",
            "MA0100",
            "MA0079",
            "VSTHRD101",
            "AsyncFixer05",
            "AsyncFixer06",
            "EPC12",
            "EPC13",
            "ERP022",
            "MT1012",
            "IDE1006",
        ];
        foreach (var diagnostic in expectedDiagnostics)
        {
            Assert.Contains(diagnostic, result.Output, StringComparison.Ordinal);
        }

        // Deduplicated rules stay quiet when their replacements report the defect.
        Assert.DoesNotContain("VSTHRD116", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("AsyncFixer04", result.Output, StringComparison.Ordinal);
    }

    // expectedDepth is the longest factory chain whose leak CA2000 still reports.
    [Theory]
    [InlineData("Headless.NET.Sdk", "local", 1)]
    [InlineData("Headless.NET.Sdk.Web", "local", 1)]
    [InlineData("PackageReference", "local", 1)]
    [InlineData("Headless.NET.Sdk", "ci", 2)]
    [InlineData("PackageReference", "ci", 2)]
    [InlineData("Headless.NET.Sdk", "ci-provider", 2)]
    [InlineData("Headless.NET.Sdk", "release", 2)]
    [InlineData("PackageReference", "release", 2)]
    [InlineData("Headless.NET.Sdk", "debug-gated", 2)]
    [InlineData("Headless.NET.Sdk", "release-warnings-opted-out", 2)]
    [InlineData("Headless.NET.Sdk", "consumer-depth-3", 3)]
    public async Task should_report_leak_behind_factories_up_to_expected_depth_when_built_in_context(
        string consumption,
        string context,
        int expectedDepth
    )
    {
        var additionalFiles = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["FactoryLeaks.cs"] = """
                using System.IO;

                namespace ConsumerProject;

                public static class FactoryLeaks
                {
                    public static int LeakBehindOneFactory()
                    {
                        var stream = OnlyFactory();
                        return stream.ReadByte();
                    }

                    public static int LeakBehindTwoFactories()
                    {
                        var stream = OuterOfTwo();
                        return stream.ReadByte();
                    }

                    public static int LeakBehindThreeFactories()
                    {
                        var stream = OuterOfThree();
                        return stream.ReadByte();
                    }

                    private static FileStream OnlyFactory() => File.OpenRead("data.bin");

                    private static FileStream OuterOfThree() => MiddleOfThree();

                    private static FileStream MiddleOfThree() => InnerOfThree();

                    private static FileStream InnerOfThree() => File.OpenRead("data.bin");

                    private static FileStream OuterOfTwo() => InnerOfTwo();

                    private static FileStream InnerOfTwo() => File.OpenRead("data.bin");
                }
                """,
        };

        if (context == "consumer-depth-3")
        {
            additionalFiles[".editorconfig"] = """
                root = true

                [*.cs]
                dotnet_code_quality.CA2000.max_interprocedural_method_call_chain = 3
                dotnet_code_quality.CA2000.max_interprocedural_lambda_or_local_function_call_chain = 3
                """;
        }

        var environment = new Dictionary<string, string>(StringComparer.Ordinal);
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);

        if (context == "debug-gated")
        {
            properties["HeadlessTreatWarningsAsErrors"] = "true";
        }

        if (context == "release-warnings-opted-out")
        {
            properties["HeadlessTreatWarningsAsErrors"] = "false";
        }

        if (context == "ci-provider")
        {
            environment["GITHUB_ACTIONS"] = "true";
        }

        // The PackageReference consumer multi-targets, so its inner builds cover that shape too.
        var usesPackageReference = consumption == "PackageReference";
        if (usesPackageReference)
        {
            properties["TargetFrameworks"] = "net9.0;net10.0";
        }

        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: usesPackageReference ? "Microsoft.NET.Sdk" : $"{consumption}/{fixture.PackageVersion}",
            targetFramework: usesPackageReference ? null : "net10.0",
            outputType: "Library",
            includePackageReference: usesPackageReference,
            extraProperties: properties,
            additionalFiles: additionalFiles,
            environmentOverrides: environment
        );

        var extraBuildArgs = context switch
        {
            "ci" => " -p:ContinuousIntegrationBuild=true",
            "release" or "release-warnings-opted-out" => " -c Release",
            _ => string.Empty,
        };
        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental{extraBuildArgs} -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.DoesNotContain("error CS", result.Output, StringComparison.Ordinal);

        var leaks = result.Output.Split('\n').Where(line => line.Contains("CA2000", StringComparison.Ordinal)).ToList();
        string[] frameworks = usesPackageReference ? ["net9.0", "net10.0"] : [string.Empty];
        string[] factoriesByDepth = ["'OnlyFactory()'", "'OuterOfTwo()'", "'OuterOfThree()'"];

        foreach (var framework in frameworks)
        {
            var reported = factoriesByDepth.Where(factory =>
                leaks.Exists(line =>
                    line.Contains(factory, StringComparison.Ordinal)
                    && line.Contains(framework, StringComparison.Ordinal)
                )
            );
            Assert.Equal(factoriesByDepth.Take(expectedDepth), reported);
        }
    }

    [Fact]
    public async Task should_skip_ca2000_in_test_projects_when_building_with_test_sdk()
    {
        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"Headless.NET.Sdk.Test/{fixture.PackageVersion}",
            targetFramework: "net10.0",
            includePackageReference: false,
            extraProperties: new Dictionary<string, string>(StringComparer.Ordinal) { ["OutputType"] = "Library" },
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["TestDisposableConsumer.cs"] = """
                using System.IO;

                namespace ConsumerProject;

                public static class TestDisposableConsumer
                {
                    public static int read_without_disposing(string path)
                    {
                        var stream = File.OpenRead(path);
                        return stream.ReadByte();
                    }
                }
                """,
            }
        );

        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental -p:ContinuousIntegrationBuild=true -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.DoesNotContain("CA2000", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Headless.NET.Sdk", "", true)]
    [InlineData("Headless.NET.Sdk", "IsTestHarnessProject", false)]
    [InlineData("Headless.NET.Sdk.Test", "", false)]
    public async Task should_report_hard_coded_keys_and_certificates_only_when_project_is_production(
        string sdkName,
        string projectKindProperty,
        bool expectReported
    )
    {
        var extraProperties = new Dictionary<string, string>(StringComparer.Ordinal) { ["OutputType"] = "Library" };

        if (projectKindProperty.Length > 0)
        {
            extraProperties[projectKindProperty] = "true";
        }

        await using var project = await ConsumerProject.CreateAsync(
            fixture.PackageVersion,
            fixture.PackageSourceDirectory,
            sdk: $"{sdkName}/{fixture.PackageVersion}",
            targetFramework: "net10.0",
            includePackageReference: false,
            extraProperties: extraProperties,
            additionalFiles: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["HardCodedSecrets.cs"] = """
                using System.Security.Cryptography;
                using System.Security.Cryptography.X509Certificates;

                namespace ConsumerProject;

                public static class HardCodedSecrets
                {
                    public static void AssignKey(SymmetricAlgorithm algorithm)
                    {
                        algorithm.Key = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 };
                    }

                    public static void LoadCertificate(string password)
                    {
                        var bytes = new byte[] { 1, 2, 3, 4 };
                #pragma warning disable SYSLIB0057 // CA5403 watches the obsolete constructors.
                        using var certificate = new X509Certificate2(bytes, password);
                #pragma warning restore SYSLIB0057
                    }
                }
                """,
            }
        );

        // CI turns warnings into errors, so the production build fails and the others must build clean.
        var result = await project.RunDotNetAsync(
            $"build {Quote(project.ProjectFilePath)} --no-incremental -p:ContinuousIntegrationBuild=true -p:RestoreConfigFile={Quote(project.NuGetConfigPath)}"
        );

        Assert.DoesNotContain("error CS", result.Output, StringComparison.Ordinal);
        Assert.True(result.ExitCode == 0 != expectReported, result.Output);
        Assert.Equal(expectReported, result.Output.Contains("CA5390", StringComparison.Ordinal));
        Assert.Equal(expectReported, result.Output.Contains("CA5403", StringComparison.Ordinal));
    }
}

# Headless.NET.Sdk

`Headless.NET.Sdk` is an opinionated MSBuild SDK family for .NET projects. It is consumer-facing build infrastructure that standardizes evaluation order, restore policy, analyzers, packaging, and test execution across any compatible .NET repository. The SDK family is available to any compatible .NET project and is not specific to Headless Framework.

Release notes are maintained in [GitHub Releases](https://github.com/xshaheen/headless-sdk/releases).

## Support contract

- The package family is built and packed with the repository-pinned .NET 11 SDK, and its consumer-build suite also runs on the .NET 10 SDK, so both SDK lines are validated. Headless does not restrict consumer target frameworks; compatibility is determined by the selected Microsoft SDK and its installed targeting packs or workloads.
- Every MSBuild project must declare its target framework explicitly. Headless does not infer one.
- All five consumption modes below are first-class. Build, pack, analyzer, and application policy
  is identical; the documented restore bootstrap is required for PackageReference mode.
- Package assets apply only to the project that opts in. The packages do not ship `buildTransitive` assets.
- Multi-targeting outer builds remain supported through `buildMultiTargeting`; inner builds receive the normal `build` contract exactly once.
- Named quality policies are authoritative. The analyzer infrastructure and CI quality gates are not consumer opt-outs; the two shipped banned-symbol lists retain the documented whole-policy and per-list opt-outs. A local inner loop may skip analyzers during build or live analysis, but CI and AI-agent builds always run them.

## Package family

| Package | Microsoft SDK | Intended project |
| --- | --- | --- |
| `Headless.NET.Sdk` | `Microsoft.NET.Sdk` | Libraries, console apps, and the shared baseline |
| `Headless.NET.Sdk.Web` | `Microsoft.NET.Sdk.Web` | ASP.NET Core and Web API apps |
| `Headless.NET.Sdk.Test` | `Microsoft.NET.Sdk` | Microsoft Testing Platform test projects |
| `Headless.NET.Sdk.Razor` | `Microsoft.NET.Sdk.Razor` | Razor class libraries |
| `Headless.NET.Sdk.BlazorWebAssembly` | `Microsoft.NET.Sdk.BlazorWebAssembly` | Blazor WebAssembly apps |
| `Headless.NET.Sdk.WindowsDesktop` | `Microsoft.NET.Sdk.WindowsDesktop` | WPF and Windows Forms apps |

Satellite packages are self-contained: each carries the shared base assets plus its project-type wrapper, so resolving a satellite does not depend on a separate Headless SDK package version.

## Feed setup

Stable releases on NuGet.org require no additional package source. To consume a GitHub Packages build, authenticate with an account or token that can read the package, then add the account feed to the consumer's `nuget.config`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="github" value="https://nuget.pkg.github.com/xshaheen/index.json" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="github">
      <package pattern="Headless.NET.Sdk*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
  <auditSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
  </auditSources>
</configuration>
```

Do not commit credentials to the repository. Supply them through the supported NuGet credential provider or the CI secret store.
The more-specific `Headless.NET.Sdk*` mapping keeps the family on GitHub Packages; the `*` fallback
routes all other direct and transitive packages to nuget.org and satisfies Central Package Management's
multi-source mapping requirement.

## Consumption modes

Replace `x.y.z` and the package name with the required family member.

### 1. PackageReference

Use the matching Microsoft SDK and add Headless directly:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Headless.NET.Sdk" Version="x.y.z" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

For example, `Headless.NET.Sdk.Web` is paired with `Microsoft.NET.Sdk.Web`. Because no `buildTransitive` assets ship, referenced projects are unaffected unless they also opt in.

`Headless.NET.Sdk.Test` pairs with `Microsoft.NET.Sdk`, which defaults to a library, so a test
project consumed this way must declare `<OutputType>Exe</OutputType>`. Restore does not see the
package's executable default (see below) and would not fetch the apphost the build copies.

NuGet evaluates a project for restore with `ExcludeRestorePackageImports=true`, which skips the
`build` assets of every referenced package. Consequently, no PackageReference restore receives the
Headless restore-time audit, lock, and audit-warning policy, whether or not `obj/` already exists.
Repositories using this mode must bootstrap those restore settings in `Directory.Build.props` (or
equivalent restore CLI arguments):

```xml
<Project>
  <PropertyGroup>
    <NuGetAudit>true</NuGetAudit>
    <NuGetAuditMode>all</NuGetAuditMode>
    <NuGetAuditLevel>low</NuGetAuditLevel>
    <RestoreLockedMode
      Condition="Exists('$(MSBuildProjectDirectory)/packages.lock.json')"
    >true</RestoreLockedMode>
    <WarningsNotAsErrors>$(WarningsNotAsErrors);NU1900;NU1901;NU1902;NU1903;NU1904;NU1905</WarningsNotAsErrors>
  </PropertyGroup>
</Project>
```

This limitation is specific to PackageReference restore. MSBuild SDK resolution loads Headless
props before restore, and all modes receive the same build-time project policy.

When a PackageReference build finds restore settings weaker than this bootstrap, it reports warning
`HSDK001` and names the missing settings. Unset audit values take NuGet's defaults, so a
`net10.0`-or-later project needs no audit settings, but an earlier target framework needs
`NuGetAuditMode=all`. On CI, the warning also requires `RestoreLockedMode=true` when a lock file
exists. Like any MSBuild warning, `HSDK001` fails CI and AI-agent builds. Set `RestoreLockedMode`
in `Directory.Build.props` or on the command line; the check does not see a value set in the
project file.

### 2. Project SDK

Pin the SDK in the project declaration:

```xml
<Project Sdk="Headless.NET.Sdk/x.y.z">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>
</Project>
```

The version may be omitted only when SDK resolution supplies it through `global.json`.

### 3. Additional SDK

Layer Headless over an already selected Microsoft SDK:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <Sdk Name="Headless.NET.Sdk" Version="x.y.z" />

  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>
</Project>
```

The base SDK need not be Microsoft's. Use this form, not PackageReference, to add Headless to a
project whose SDK comes from another package, such as an Aspire AppHost:

```xml
<Project Sdk="Aspire.AppHost.Sdk/13.6.1">
  <Sdk Name="Headless.NET.Sdk" Version="x.y.z" />

  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
</Project>
```

The Aspire AppHost SDK sets `IsAspireHost=true`, which turns off CA1707 for its generated members.
Aspire 13.6 reports ASPIRE010 unless the AppHost sets `AspireUseCliBundle=true` or suppresses
ASPIRE010. Headless escalates that warning to an error in CI and AI-agent builds.

### 4. `global.json` MSBuild SDK resolution

Pin one or more family members centrally:

```json
{
  "sdk": {
    "version": "11.0.100",
    "rollForward": "disable"
  },
  "msbuild-sdks": {
    "Headless.NET.Sdk": "x.y.z",
    "Headless.NET.Sdk.Web": "x.y.z",
    "Headless.NET.Sdk.Test": "x.y.z",
    "Headless.NET.Sdk.Razor": "x.y.z",
    "Headless.NET.Sdk.BlazorWebAssembly": "x.y.z",
    "Headless.NET.Sdk.WindowsDesktop": "x.y.z"
  }
}
```

Projects can then use the versionless form:

```xml
<Project Sdk="Headless.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>
</Project>
```

### 5. .NET 10 and later file-based apps

Use the SDK directive. The file-app host of the .NET 10 or later SDK supplies the file app's target framework; the Headless target-framework inference feature is not involved.

```csharp
#:sdk Headless.NET.Sdk@x.y.z

Console.WriteLine("Hello from Headless");
```

```bash
dotnet run App.cs
```

File-based apps always receive the shipped file-app analyzer profile. The relaxation is automatic because the single-file source model differs from a normal project; there is no Headless opt-out switch for it.

All six family members accept `#:sdk`. The Blazor WebAssembly and Windows Desktop wrappers preserve
their Headless identity over the base Microsoft SDK for file apps because a single source file cannot
author Blazor, WPF, or Windows Forms project items. This also avoids browser workload, Native AOT, and
legacy Windows Desktop assumptions that the generated file project cannot satisfy. Normal project
consumption retains the specialized Microsoft SDKs and their full behavior.

## Build and analysis baseline

The SDK establishes nullable reference types, implicit usings, latest C#, deterministic output, static-graph restore, XML documentation output, `AnalysisLevel=latest-all`, all analyzer categories, and code-style enforcement.

The following analyzer packages are injected as private, implicit dependencies for every consumer:

- `Meziantou.Analyzer`
- `Microsoft.CodeAnalysis.BannedApiAnalyzers`
- `AsyncFixer`
- `Microsoft.VisualStudio.Threading.Analyzers`
- `SmartAnalyzers.MultithreadingAnalyzer`
- `ErrorProne.NET.CoreAnalyzers`

The sole self-reference exception is a project whose evaluated `PackageId` is
`Meziantou.Analyzer`; Headless omits that one analyzer reference so the analyzer package can use
the SDK without depending on itself. The other five analyzer references and all mandatory policy
still apply.

CSharpier owns formatting and layout; the SDK does not inject formatting analyzer packages.

The bundled general, Newtonsoft.Json, and guard-clause banned-symbol lists are enabled by default. The guard-clause list bans the BCL throw helpers `ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrEmpty` and `ThrowIfNullOrWhiteSpace`, every `ArgumentOutOfRangeException.ThrowIf*`, and `ObjectDisposedException.ThrowIf`, and points to the `Headless.Checks` `Argument.*` and `Ensure.*` guards instead. Consumers can disable the complete banned-symbol policy with `DisableSupportBannedSymbols=true`, or disable any list independently through `IncludeDefaultBannedSymbols=false`, `BannedNewtonsoftJsonSymbols=false`, and `BannedGuardClauseSymbols=false`. The `Microsoft.CodeAnalysis.BannedApiAnalyzers` package remains part of the analyzer infrastructure.

Each defect class is reported by one rule. Where packages overlap, the SDK keeps the rule with the
broader trigger set or a code fix and sets the duplicates to `none`. Examples: CA1849 reports blocking
calls in async code, replacing VSTHRD103, AsyncFixer02, and MA0042. MA0001, MA0074, and MA0011
report culture and comparison defaults, replacing CA1304, CA1305, CA1307, CA1309, CA1310, and CA1311.
CA2025 and MA0100 complement each other on unawaited tasks inside `using` scopes, replacing
AsyncFixer04. CA2259 reports `[ThreadStatic]` on instance fields, replacing VSTHRD116. VSTHRD002
reports synchronous waits as a suggestion, because most are deliberate sync bridges. The Visual
Studio extension rules that depend on JoinableTaskFactory (VSTHRD001, VSTHRD004, VSTHRD010,
VSTHRD011, VSTHRD012, VSTHRD102, VSTHRD106, VSTHRD108, VSTHRD109, VSTHRD112, VSTHRD113, and
VSTHRD115) are off, as are the legacy WebForms/MVC taint rules (CA3001–CA3012) and obsolete .NET
Framework 4.x deserializer rules (CA2300–CA2322). CA2000, CA5390 (hard-coded encryption key), and
CA5403 (hard-coded certificate) stay active as warnings in production projects and are off in test and
test-harness projects, where their dataflow analysis is slow. These rules therefore no longer report a
real key or certificate committed in test code. The comment beside each `none` entry in
`Headless.NET.Sdk.Analyzers.editorconfig` names the rule that replaces it or why it is off. A
consumer `.editorconfig` can re-enable any of them. While the guard-clause banned-symbol list is
active, CA1510 through CA1513 are off, because they recommend the helpers that the list bans.

CA2000 follows an object two method calls deep in CI and AI-agent builds, and one call deep in local
builds and the editor, instead of the analyzer's default three. The shorter search is cheaper but
misses a leak that shows only through a longer chain of factory methods, so a leak behind two factory
methods first appears in CI. To see it locally, build with `--no-incremental
-p:ContinuousIntegrationBuild=true`. To use one depth in every build, set
`dotnet_code_quality.CA2000.max_interprocedural_method_call_chain` and
`dotnet_code_quality.CA2000.max_interprocedural_lambda_or_local_function_call_chain` in a consumer
`.editorconfig`; `3` restores the analyzer's default.

The SDK also ships `vs-threading.SyncMethodsToExcludeFromVSTHRD103.Headless.txt` for consumers that
re-enable VSTHRD103. It stops VSTHRD103 from reporting synchronous calls that do no I/O and no
blocking wait inside async methods: EF Core `Add`/`AddRange` and `IDbContextFactory.CreateDbContext`,
`MemoryStream`, `StringReader`, and `StringWriter` operations, `CancellationTokenSource.Cancel`,
`Timer.Dispose`, and xUnit/NUnit assertions over synchronous delegates. The analyzer merges every
`vs-threading.SyncMethodsToExcludeFromVSTHRD103*.txt` additional file, so a consumer adds its own
exclusions in a separately named file. CA1849 has no exclusion mechanism.

The SDK owns the versions of all six implicit analyzer references. Central Package Management
consumers must not add `PackageVersion` entries for those analyzer IDs. SDK-form consumption rejects
them as SDK-defined implicit references with NU1009; PackageReference consumption rejects conflicting
central versions against the package family's exact dependency ranges.

Headless adds its extra global usings only when `ImplicitUsings` is `enable` or `true` and the target framework is compatible with `net8.0`. Older or custom TFMs remain valid consumers without receiving namespaces that may not exist in their reference assemblies. Setting `ImplicitUsings=disable` prevents both the Microsoft implicit-usings feature and the Headless additions.

### Supported customization properties

The following properties are the supported consumer configuration surface. An empty value receives
the listed default; explicit values win unless the behavior is identified as mandatory below.

| Property | Default | Contract |
| --- | --- | --- |
| `DisableDocumentationWarnings` | `true` | Set `false` to report CS1573 and CS1591 while keeping XML documentation generation enabled (including for test projects). |
| `GenerateDocumentationFile` | `true` (`false` for test and test-harness projects) | Emits XML documentation files for libraries and apps, and skips them by default for non-packable test/test-harness projects. An explicit value wins. |
| `HeadlessEnforceConfigureAwait` | `false` | Set `true` to enable CA2007 through the shipped analyzer profile. |
| `DisableSponsorLink` | enabled unless `false` | Set `false` to retain SponsorLink and Moq analyzers that Headless removes by default. |
| `DisableSupportBannedSymbols` | `false` | Set `true` to omit all shipped banned-symbol lists. The banned-API analyzer package remains available. |
| `IncludeDefaultBannedSymbols` | `true` | Set `false` to omit the general .NET banned-symbol list. |
| `BannedNewtonsoftJsonSymbols` | `true` | Set `false` to permit Newtonsoft.Json APIs while retaining the general list. |
| `BannedGuardClauseSymbols` | `true` | Set `false` to permit the BCL guard-clause throw helpers (`ArgumentNullException.ThrowIfNull` and siblings) while retaining the other lists. |
| `HeadlessEmitInternalsVisibleToAttributes` | `true` | Set `false` when the project owns its friend-assembly list. |
| `HeadlessEmitClsCompliantAttribute` | `true` | Set `false` when the project supplies its own `CLSCompliant` attribute. |
| `HeadlessEnableStrictSystemTextJsonRuntimeDefaults` | `false` | Enables the two process-wide strict System.Text.Json runtime switches for TFMs compatible with `net9.0`. |
| `HeadlessRuntimeAsync` | `true` for TFMs compatible with `net11.0`, `false` for WebAssembly | Compiles async methods with .NET 11 runtime async (`runtime-async=on`) instead of compiler state machines. A multi-targeted project gets it only in its `net11.0`-or-later builds. Set `false` to opt out. A `runtime-async` value already in `Features` is kept. |
| `HeadlessUpdatedMemorySafetyRules` | `true` when `LangVersion=preview` and the project does not reference `Microsoft.Windows.CsWin32` | Adds the `updated-memory-safety-rules` compiler feature, so `unsafe` on a member propagates to its callers. Set `false` to opt out. |
| `AllowUnsafeBlocks` | `true` | Allows `unsafe` code without a per-project opt-in. An explicit value wins. |
| `PublishAot` | unset | When `true`, the publish skips the XML documentation file (`PublishDocumentationFiles`, `PublishDocumentationFile` and `PublishReferencesDocumentationFiles` become `false`): a Native AOT app does not ship it, and the .NET 11 optimized publish fails with MSB3030 when asked to copy it. |
| `IlcGenerateMstatFile`, `IlcGenerateDgmlFile` | `true` | Make a Native AOT publish write the size and dependency-graph files that tools such as sizoscope read. They have no effect unless the project publishes Native AOT. |
| `HeadlessSymbolFormat` | `embedded` (`none` for Blazor WebAssembly) | Accepts `embedded`, `snupkg`, or `none`. |
| `EnablePackageValidation` | `true` (`false` for `PackAsTool`) | Enables Microsoft package validation for ordinary packages; Microsoft disables API compatibility validation for tool packages. Consumers may explicitly disable it. |
| `GenerateSBOM` | `false` | Generates an SPDX SBOM inside the package when enabled. |
| `HeadlessPinProjectReferenceVersions` | `false` | Set `true` to pack each `ProjectReference` as an exact `[x.y.z]` dependency instead of NuGet's `>= x.y.z`. See [Sibling package versions](#sibling-package-versions). |
| `ReportAnalyzer` | unset | Compiler per-analyzer timing report. It is opt-in diagnostics everywhere (local, AI-agent, and CI) because timing every analyzer callback costs build time on every compile. Pass `-p:ReportAnalyzer=true` when profiling analyzers. |
| `HeadlessWriteAnalyzerErrorLog` | `false` | Set `true` to write Roslyn's SARIF v2.1 diagnostic log to `$(IntermediateOutputPath)analyzers.sarif` during `CoreCompile` and force build analyzers on for that compile, so verification gates can read analyzer findings without recompiling under `dotnet format analyzers`. When paired with `HeadlessAnalyzeProjectsFile`, only listed projects emit SARIF logs. An explicit `ErrorLog` wins, and design-time builds skip it. |
| `HeadlessAnalyzeProjectsFile` | unset | Path to a newline-separated list of `MSBuildProjectName` values for build-orchestrator runs (sharded CI analyzer jobs or affected-scope local verification). Listed projects run Roslyn analyzers (and emit SARIF logs when `HeadlessWriteAnalyzerErrorLog=true`); unlisted transitive dependencies still compile normally without repeating analyzer passes. An empty or missing file is a no-op, and design-time builds skip it. |
| `IsTestHarnessProject` | `false` | Applies test-library defaults without creating an executable test host. With `Headless.NET.Sdk.Test` it also forces `OutputType=Library`, `IsTestProject=false`, and `IsTestingPlatformApplication=false`, so `dotnet test` skips the harness. |
| `EnableCodeCoverage` | `true` on CI, otherwise unset | Adds MTP coverage arguments when `true`. |
| `HeadlessCoverageSettingsPath` | packaged Test SDK path | Absolute path to the SDK-owned `default.runsettings`; query this evaluated property when an external runner needs the canonical coverage denominator policy. |
| `EnableDefaultTestSettings` | enabled unless `false` | Set `false` to own all MTP command-line defaults. |
| `MinimumExpectedTests` | `1` | Sets the MTP minimum-test guard. Set `0` to omit only the SDK-supplied `--minimum-expected-tests` argument; this does not guarantee that a zero-test run succeeds. |
| `EnableXunitEntryPointDisableWarnings` | `true` when a supported xUnit v3 package is directly referenced | xUnit v3 4.0.1 and later wrap their generated entry point and AOT source in `#pragma warning disable` when `XUNIT_GENERATED_DISABLE_WARNINGS` is defined, so analyzer warnings cannot fail a build on code the consumer does not own. Set `false` to prevent the SDK from adding the constant. |
| `OptimizeTestRun` | enabled unless `false` | Set `false` to keep analyzers enabled during MTP's test-build phase. |
| `EnableTestDumps` | `true` on CI and in AI-agent builds, otherwise unset | Adds the MTP `--crashdump` and `--hangdump` (10-minute timeout) arguments when `true`. Each extension relaunches the test host under a controller process, which costs about 0.2 s per run, so interactive local runs leave them off. An explicit value wins, including `false` in an agent build. |
| `RunAnalyzersDuringBuild` | `true` | Set `false` in a local inner loop to compile without analyzers, about 40% faster; editor live analysis still reports findings. CI and AI-agent builds force it back to `true`. |
| `RunAnalyzersDuringLiveAnalysis` | `true` | Set `false` locally to stop editor background analysis while builds still analyze. CI and AI-agent builds force it back to `true`. |
| `StampVersion` | unset | Set `true` to stamp a local build with the commit. CI, pack, and publish builds are always stamped. See [Commit stamp in local builds](#commit-stamp-in-local-builds). |
| `DisableSupportPackageInformation` | `false` | Set `true` to opt out of Headless package metadata and symbol policy. |
| `SearchReadmeFileAbove` | `false` | Searches parent directories for a package README. |
| `DisableReadme` | `false` | Prevents automatic package README discovery and packing. |
| `DisablePackageLogo` | `false` | Prevents automatic `logo.png` discovery and packing. |
| `HeadlessPackageIconPath` | unset | Packs this file, relative to the project or absolute, as the package icon instead of a discovered `logo.png`. Use it when the icon lives outside the project and solution directories, such as a repository `assets/` folder. An explicit `PackageIcon` still wins. |
| `DisableSupportCopyright` | `false` | Prevents Headless copyright generation. |
| `Copyright` | `Copyright © <Company>` | Goes into the assembly and the package. Without a `Company`, it names `Authors`, then the assembly. It has no build year, because a year from the clock would make one commit build different binaries in different years. An explicit value wins. |
| `CopyrightYearStart` | unset | Adds this year to the default `Copyright`: `2024` gives `Copyright © <Company> 2024`. For a range, set `Copyright` yourself. |
| `DisableSupportEmbedBinlog` | `false` | Prevents Headless configuration inputs from being embedded in binlogs. |
| `DisableSupportWebContainer` | `false` | Prevents Web container defaults from being evaluated. |
| `EnableSdkContainerSupport` | `true` for Web projects on GitHub Actions | Enables the Microsoft SDK container targets; an explicit value wins. |
| `ContainerRegistry` | `ghcr.io` for Web projects on GitHub Actions | Overrides the target container registry. |
| `ContainerRepository` | `<owner>/<repository>/<assembly>` in kebab case, so each Web project publishes its own image | Overrides the target container repository. |
| `ContainerImageTagsMainVersionPrefix` | `1.0` | Sets the prefix used for main-branch run-number tags. A main build whose `$(Version)` is set, including by a target such as MinVer, is tagged with that version instead; `+` build metadata becomes `-`. |
| `ContainerImageTagsIncludeLatest` | `true` | Set `false` to omit `latest` from main-branch image tags. |
| `ContainerImageTags` | `prefix.run-number;latest` on main, otherwise `0.0.1-preview.sha` | Overrides the complete semicolon-separated image tag set. |
| `HeadlessSuppressNonPackablePackWarning` | `true` | Set `false` to retain the Microsoft warning for packing a non-packable project. |
| `HeadlessConfigFilesDir` | solution directory, then project directory | Overrides the explicit scaffold target's destination. |
| `HeadlessCopyDefaultConfigFilesToSolutionDir` | `false` | Selects all scaffold files when the target is explicitly invoked. |
| `HeadlessCopyEditorConfigToSolutionDir` | `false` | Selects only `.editorconfig`. |
| `HeadlessCopyCSharpierIgnoreToSolutionDir` | master selector | Selects only `.csharpierignore`. |
| `HeadlessCopyGitIgnoreToSolutionDir` | master selector | Selects only `.gitignore`. |
| `HeadlessCopyGitAttributesToSolutionDir` | master selector | Selects only `.gitattributes`. |
| `HeadlessOverwriteConfigFiles` | `false` | Allows the explicit scaffold target to replace existing files. |

The explicit target framework, six analyzer packages, analyzer configuration, CI and AI-agent analyzer execution, CI warning gate,
NuGet audit policy, and SDK-owned MTP extension
versions are mandatory policy. Legacy analyzer/configuration opt-out names do not disable them.

### Inner-loop performance

Analyzers cost roughly 40% of compile time on a typical library. A developer who wants faster
local builds can keep analysis in the editor and skip it during build. Set the property in
`Directory.Build.props` for the whole team, or in a user-local props file that it imports:

```xml
<PropertyGroup>
  <RunAnalyzersDuringBuild>false</RunAnalyzersDuringBuild>
</PropertyGroup>
```

Findings still reach the developer through the editor, and CI and AI-agent builds enforce them.
Do not pass it as a global property (`-p:` or `Directory.Build.rsp`): a global property overrides
the CI and AI-agent re-assertion, so those builds would skip analyzers too.
Keep editor background analysis scoped to open files: that is the default in Visual Studio and in
VS Code (`dotnet.backgroundAnalysis.analyzerDiagnosticsScope`). In Rider, leave solution-wide
analysis off on large solutions.

A build that skipped analyzers does not hide findings from the next one: when the switch changes, the
project recompiles, and its analyzers run.

### Commit stamp in local builds

A local build leaves the commit out of the assembly. The MinVer version, the commit id in
`AssemblyInformationalVersion`, and the SourceLink file all change with every commit, so stamping them
recompiles every project after each commit, amend, or rebase, although no source changed. A local
assembly therefore reports version `1.0.0` (or the `Version` that the project sets), and its symbols
point at local files.

These builds keep the full stamp:

- CI builds: a detected CI provider, or `ContinuousIntegrationBuild=true`
- `dotnet pack` and `dotnet publish`
- builds with `GeneratePackageOnBuild=true` or `DeployOnBuild=true`
- any build with `StampVersion=true`

Set `StampVersion=true` yourself in these cases, because the SDK cannot detect that the output ships:

- A local `dotnet build` followed by `dotnet pack --no-build` or `dotnet publish --no-build`. Set it on the
  build. Otherwise the package or the publish folder holds assemblies that report `1.0.0`.
- `msbuild -t:Pack` or `msbuild -t:Publish`.
- A local build with `GeneratePackageOnBuild=true` in one project. The projects it references are stamped
  only if they see the property too, so set `StampVersion` in `Directory.Build.props`.

`MinVerSkip`, `IncludeSourceRevisionInInformationalVersion`, and `EnableSourceLink` values that you set win
over this policy, and `MinVerVersionOverride` still applies locally. As an [additional
SDK](#3-additional-sdk), set `EnableSourceLink=true` in the project file: Headless cannot tell a value in
`Directory.Build.props` from the .NET SDK's default there. Other versioning tools, such as
Nerdbank.GitVersioning, are not affected and still change the version with each commit.

## CI, restore, and vulnerability policy

Headless detects common CI provider environment variables. Consumers can also activate CI behavior with `ContinuousIntegrationBuild=true`; there is no separate `IsContinuousIntegration` input.

On CI, the SDK authoritatively enables:

- compiler, nullable, code-analysis, and MSBuild warnings as errors;
- preview target-framework warnings.

`ReportAnalyzer` stays unset by default everywhere (local, AI-agent, and CI): it times every
analyzer callback on every compile while most CI builds run quiet and discard the timing table.
Pass `-p:ReportAnalyzer=true` when profiling analyzer budgets.

The Microsoft `NETSDK1138` warning remains visible but non-fatal on CI. End-of-life frameworks do
not receive security fixes, but Headless does not reject them when the selected Microsoft SDK can
still target them.

NuGet audit findings stay warnings in every build, CI and AI-agent builds included. `NU1901`
through `NU1904` report a known low, moderate, high, or critical vulnerability, and `NU1900` and
`NU1905` report missing audit data. A finding depends on the advisory database rather than on the
change being built, so an error would fail unrelated pull requests the day an advisory is published.
The warnings keep every finding visible; patch or pin the package as security work. A repository
that wants a hard gate adds the codes to its own `WarningsAsErrors`, which NuGet honors ahead of the
SDK's `WarningsNotAsErrors`:

```xml
<WarningsAsErrors>$(WarningsAsErrors);NU1903;NU1904</WarningsAsErrors>
```

NuGet audit is always enabled with `NuGetAuditMode=all` and `NuGetAuditLevel=low`, covering direct
and transitive dependencies.

Locked restore is enforced on CI only when the project has opted in by committing `packages.lock.json`, or when `NuGetLockFilePath` identifies an existing lock file. Projects without a lock file are restored normally.

### AI coding-agent builds

Headless detects common AI coding-agent environments (Claude Code, Codex CLI, Cursor, Copilot CLI/agent, Gemini CLI, Windsurf, Zed, Cline, Aider, and others) and treats warnings as errors for those sessions, so an agent fixes warnings in the same session instead of leaving them for CI. Agent detection deliberately does **not** activate CI behavior: no SBOM generation, no locked restore, no coverage defaults. Test projects do get crash and hang dumps (`EnableTestDumps`), because an agent run is unattended like CI: nobody attaches a debugger, and a hung test otherwise holds the run until something outside kills it.

Unlike CI detection, this signal is consumer-overridable: set `HeadlessIsLlmContext=false` in `Directory.Build.props` or the project file to opt out of both the warning gate and the dump default, or `HeadlessIsLlmContext=true` to force them on. Set `EnableTestDumps=false` to keep the warning gate without dumps.

## Test SDK contract

`Headless.NET.Sdk.Test` is Microsoft Testing Platform only. It defaults test hosts to `OutputType=Exe` (PackageReference consumers declare it themselves), `IsTestProject=true`, `IsPackable=false`, and `IsPublishable=false`, and supplies restore-visible MTP extensions for crash dumps, hang dumps, hot reload, retry, TRX reporting, and coverage. Default execution includes TRX output and a minimum expected test count; coverage is enabled on CI, and crash and hang dumps on CI and in AI-agent builds.

The test framework remains consumer-selected. For example:

```xml
<Project Sdk="Headless.NET.Sdk.Test/x.y.z">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="xunit.v3.mtp-v2" Version="4.0.0" />
  </ItemGroup>
</Project>
```

When the command-line host is the .NET 10 or .NET 11 SDK, Microsoft Testing Platform also requires the
repository `global.json` to select the MTP runner. Add this top-level entry alongside the existing
`sdk` configuration:

```json
{
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

Without that entry, these SDKs route `dotnet test` through VSTest and Microsoft Testing Platform
rejects the invocation before discovering tests. The `DOTNET_TEST_RUNNER` environment variable of the .NET 11 SDK overrides the `global.json` entry for one session. This host requirement does not restrict the test
project's `TargetFramework`.

### Coverage settings contract

`Headless.NET.Sdk.Test` owns the coverage denominator policy in its packaged
`configurations/default.runsettings`. During project-evaluated test runs, setting
`EnableCodeCoverage=true` adds `--coverage` and one `--coverage-settings` argument whose value is
the evaluated `HeadlessCoverageSettingsPath` property.

Microsoft Testing Platform's `--test-modules` mode runs prebuilt assemblies without evaluating the
test project, so SDK-injected `TestingPlatformCommandLineArguments` are not available. External
build tooling should evaluate the test project first, capture the single-line property value, and
pass it to the module invocation:

```text
dotnet msbuild tests/MyProject.Tests/MyProject.Tests.csproj -getProperty:HeadlessCoverageSettingsPath -nologo -v:quiet
dotnet test --test-modules 'tests/**/bin/Release/**/*.Tests.dll' --root-directory <repository-root> --minimum-expected-tests 1 --coverage --coverage-settings "<value-from-the-command-above>"
```

Treat the query result as a fully qualified path and verify that it exists before invoking the
module runner. This keeps module-based runners on the packaged SDK coverage denominator policy
instead of copying the runsettings into consumer repositories. The required follow-up for Headless
Framework PR #814 is to resolve this property for its module-based runner, retain its Cobertura
regression verifier, and remove the duplicated `eng/coverage.runsettings`; that framework change
and any SDK version bump are outside this repository change.

On a Linux or macOS build host, a build that leaves `EnableCodeCoverage` unset or `false` keeps the coverage extension but does not
copy its native profilers (`runtimes/*/native`, about 43 MB per test project) into the output or
list them in `*.deps.json`. `--coverage` stays a valid run-time option. With the packaged coverage
settings on Linux and macOS, coverage instruments managed modules statically and does not load those
profilers, so a module runner that passes `--coverage` to such a build collects the same coverage.
Windows build hosts still copy the profilers, because Windows coverage may load them.

The Test SDK owns the versions of its six implicit MTP extension references. Central Package Management consumers must not add `PackageVersion` entries for those extension IDs; NuGet rejects central versions for SDK-defined implicit references with NU1009. The consumer's test-framework version remains centrally manageable.

VSTest classification, `Microsoft.NET.Test.Sdk`, and VSTest logger defaults are not part of this contract. Shared test harness libraries can use `IsTestHarnessProject=true` to receive test analysis defaults without becoming executable test hosts.

## Packaging and supply-chain behavior

### SBOM

SBOM generation is a reliable opt-in:

```xml
<PropertyGroup>
  <GenerateSBOM>true</GenerateSBOM>
</PropertyGroup>
```

The package family carries the `Microsoft.Sbom.Targets` dependency so opting in changes generation behavior, not restore availability. The default is `false`.

Headless owns the transitive `Microsoft.Sbom.Targets` version; consumers do not add a direct or central reference for it.

### Symbols

`HeadlessSymbolFormat` controls non-test symbol packaging:

| Value | Behavior |
| --- | --- |
| `embedded` | Default. Uses embedded PDBs and does not create a symbol package. |
| `snupkg` | Produces portable symbols in a `.snupkg`. |
| `none` | Does not package symbols. This is the Blazor WebAssembly default to avoid shipping debug data to browsers. |

Explicit consumer `IncludeSymbols` and `SymbolPackageFormat` values remain authoritative. For portable PDBs, use `HeadlessSymbolFormat=snupkg`; the Microsoft SDK initializes `DebugType=portable` before Headless can distinguish an explicit value from the default.

The `embedded` and `snupkg` formats default `EmbedUntrackedSources=true` so sources the repository does not track (source-generator output, generated files under `obj/`) stay debuggable from the PDB; SourceLink cannot fetch untracked files. Consumer-set values win, and `none` stays on Microsoft defaults.

### Sibling package versions

NuGet packs a `ProjectReference` as a `>= x.y.z` dependency, so a consumer may resolve one of your packages against a newer version of the package it references. When sibling packages ship together and compile against each other's internals (`InternalsVisibleTo`), that mix restores cleanly and fails at run time with `MissingMethodException` or `TypeLoadException`. Opt in to exact ranges in the packing project or a shared `Directory.Build.props`:

```xml
<PropertyGroup>
  <HeadlessPinProjectReferenceVersions>true</HeadlessPinProjectReferenceVersions>
</PropertyGroup>
```

Each packed `ProjectReference` dependency becomes `[x.y.z]`, the referenced project's own package version, in every target framework group, so NuGet rejects a mixed set at restore. A version that already starts with `[` is kept. A project that packs its own `NuspecFile` declares its dependencies itself and is unaffected. The default is `false`, which keeps NuGet's range.

NuGet has no supported setting for this range, so Headless hooks NuGet's internal `_GetProjectReferenceVersions` target. If a future .NET SDK stops running that target, a pack with the property set fails with `HSDK002` instead of silently packing open ranges.

### Package metadata

Headless sets repository metadata and discovers a project README, icon, license file, and third-party notices when present. It does not inject the Headless author's name into consumer `Authors` or `Company` properties. This repository deliberately ships its own packages without license metadata until a license is chosen.

## Runtime and application behavior

- Non-test, non-Web applications default to `RollForward=LatestMajor`. Web apps keep the .NET default, so a server without the pinned major runtime fails to start instead of serving traffic on an untested major version.
- Non-Web executable projects default to .NET tool packaging.
- Web projects on GitHub Actions receive SDK container defaults for `ghcr.io`, one image repository per project, and deterministic branch/tag calculation. Set `DisableSupportWebContainer=true` only when the project owns its container policy.
- `HeadlessEnableStrictSystemTextJsonRuntimeDefaults=true` enables the .NET runtime switches for required constructor parameters and nullable annotations on TFMs compatible with `net9.0`. It is off by default because these process-wide switches can break third-party serializers.
- Test projects (`IsTestProject=true`) run with idle thread-pool spinning off. See [Idle thread-pool workers in test hosts](#idle-thread-pool-workers-in-test-hosts).
- When `System.Runtime.Experimental` is referenced, Headless removes only the conflicting `System.Runtime.dll` facade from `Microsoft.NETCore.App.Ref`. The experimental package carries its own facade; leaving both references can make conflict resolution select the wrong compile-time assembly. This targeted correction is intentionally always active.

### Idle thread-pool workers in test hosts

A .NET thread-pool worker that runs out of work spins for a moment before it sleeps, in case new work arrives. A test host wakes and idles its workers constantly, and the spinning costs CPU on every run. Every project with `IsTestProject=true` therefore sets the .NET runtime option `System.Threading.ThreadPool.UnfairSemaphoreSpinLimit` to `0` in its `runtimeconfig.json`, and an idle worker sleeps at once.

The trade-off is a slower wake-up: a test that measures latency or thread-pool throughput reports worse numbers than the same code in production. Give such a project its own value. The runtime's defaults are `70` on .NET 10 and `1024` on .NET 11:

```xml
<ItemGroup>
  <RuntimeHostConfigurationOption Include="System.Threading.ThreadPool.UnfairSemaphoreSpinLimit" Value="70" />
</ItemGroup>
```

The consumer's value wins wherever it is set: in the project, `Directory.Build.props`, `Directory.Build.targets`, or `configProperties` in `runtimeconfig.template.json`. Test harness libraries (`IsTestHarnessProject=true`) and all other projects keep the runtime's default, because a production host needs the faster wake-up.

## Assembly metadata and repository scaffolding

The SDK emits Headless SDK identity metadata and, for unsigned non-test projects, conventional `InternalsVisibleTo` entries for `.Tests.Architecture`, `.Tests.Unit`, `.Tests.Integration`, and `.Tests.Acceptance`. Set `HeadlessEmitInternalsVisibleToAttributes=false` when the project owns its friend-assembly list.

Repository configuration files are scaffolded only on explicit request and existing files are preserved:

```bash
dotnet build -t:HeadlessScaffoldConfigFiles
```

Use the `HeadlessCopy*` selectors for individual files and `HeadlessOverwriteConfigFiles=true` only when replacement is intended.

The scaffolded `.editorconfig` carries editor, formatter, and ReSharper settings only. Analyzer
severities, code-style preferences, and naming rules stay in the injected configs, so an SDK upgrade
applies them without editing the consumer's `.editorconfig`. A severity line in a consumer
`.editorconfig` outranks the SDK, so keep only deliberate overrides there. A repository that copied an
earlier scaffold, which repeated every severity, should delete those copied severity lines.

## Building and publishing this repository

The repository uses the .NET SDK pinned by `global.json`. `make verify` runs the CI sequence and writes a test summary under `artifacts/proof/`; `make help` lists the faster targets. The equivalent commands:

```bash
version="0.0.0-local.$(date +%s)"
dotnet restore headless-sdk.slnx
dotnet build headless-sdk.slnx --configuration Release --no-restore -p:GeneratePackageOnBuild=false -p:MinVerVersionOverride="$version"
dotnet pack headless-sdk.slnx --configuration Release --no-restore --no-build -p:MinVerVersionOverride="$version" --output "./artifacts/packages-$version"
HEADLESS_PACKAGES_DIR="$PWD/artifacts/packages-$version" \
  dotnet test headless-sdk.slnx --configuration Release --no-restore --no-build
```

Pack under a unique version each time. The integration tests refuse a package version that is already in the NuGet cache, because the cached copy would shadow the packages under test.

The publish workflow promotes the exact packages produced by its build job, verifies SHA-256 hashes before upload, requires Linux, Windows, and macOS validation, and fails on duplicate package versions. Pull-request and `main` CI validates on Linux and Windows. Tag and manual runs publish to GitHub Packages. A published GitHub Release does not rebuild: it waits for its tag's push run to succeed, verifies that run's package family against the release tag, then pauses for approval in the protected `NuGet Release` environment before any push. Neither feed provides an atomic multi-package transaction: if a release stops after publishing only part of the family, abandon that version, fix the cause, and publish a new version. Never retry the same partial version or bypass a publication gate.

## Repository layout

```text
src/
  Headless.NET.Sdk/
  Headless.NET.Sdk.Web/
  Headless.NET.Sdk.Test/
  Headless.NET.Sdk.Razor/
  Headless.NET.Sdk.BlazorWebAssembly/
  Headless.NET.Sdk.WindowsDesktop/
tests/
  Headless.NET.Sdk.Tests.Integrations/
```

## License status

No license has been selected. Copyright is reserved; source availability does not itself grant legal rights to use, modify, or redistribute the repository or its packages.

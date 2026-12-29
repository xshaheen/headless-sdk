# Property reference

These properties are the supported way to configure the SDK. An empty value takes the default. An explicit value overrides it, except where a row says otherwise.

Some policy is mandatory and has no property: the explicit target framework, the six analyzer packages and their configuration, NuGet audit, and the versions of the test extensions.

## Agent rules

- Put a property that every project needs in `Directory.Build.props`, and a property for one project in its project file.
- Leave a property out when you want its default. A copied default stops following the SDK.

## Compiler and language

| Property | Default | Effect |
| --- | --- | --- |
| `AllowUnsafeBlocks` | `true` | Allows `unsafe` code. |
| `HeadlessRuntimeAsync` | `true` for `net11.0` or later, `false` for WebAssembly | Compiles async methods with .NET 11 runtime async instead of compiler state machines. A `runtime-async` value already in `Features` is kept. |
| `HeadlessUpdatedMemorySafetyRules` | `true` when `LangVersion=preview`, unless the project references `Microsoft.Windows.CsWin32` | Turns on the `updated-memory-safety-rules` compiler feature, so `unsafe` on a member applies to its callers. |
| `GenerateDocumentationFile` | `true`, or `false` for test and test-harness projects | Writes the XML documentation file. |
| `DisableDocumentationWarnings` | `true` | `false` reports missing documentation comments (CS1573 and CS1591). |
| `StampVersion` | Unset | `true` stamps a local build with the commit. See [Commit stamp in local builds](ci-and-restore.md#commit-stamp-in-local-builds). |

## Analyzers

See [Analyzers and banned APIs](analyzers.md) for the behavior behind these properties.

| Property | Default | Effect |
| --- | --- | --- |
| `RunAnalyzersDuringBuild` | `true` | `false` skips analyzers in local Debug builds. CI, Release, and warning-gated builds set it back to `true`. |
| `RunAnalyzersDuringLiveAnalysis` | `true` | `false` stops background analysis in the editor. CI, Release, and warning-gated builds set it back to `true`. |
| `DisableSupportBannedSymbols` | `false` | `true` removes all three banned-API lists. |
| `IncludeDefaultBannedSymbols` | `true` | `false` removes the general list. |
| `BannedNewtonsoftJsonSymbols` | `true` | `false` permits Newtonsoft.Json. |
| `BannedGuardClauseSymbols` | `true` | `false` permits `ArgumentNullException.ThrowIfNull` and similar helpers. |
| `HeadlessEnforceConfigureAwait` | `false` | `true` turns on CA2007, which requires `ConfigureAwait`. |
| `DisableSponsorLink` | `true` | `false` keeps the SponsorLink and Moq analyzers, which the SDK otherwise removes. |
| `ReportAnalyzer` | Unset | `true` reports the time that each analyzer takes. |
| `HeadlessWriteAnalyzerErrorLog` | `false` | `true` writes analyzer findings to `$(IntermediateOutputPath)analyzers.sarif` in SARIF 2.1 format, and turns analyzers on for that compile. An explicit `ErrorLog` overrides it. Design-time builds skip it. |
| `HeadlessAnalyzeProjectsFile` | Unset | The path of a file that lists project names, one per line. Only those projects run analyzers and write SARIF logs. An empty or missing file has no effect. Design-time builds skip it. |

## CI, Release, and warning gate

See [CI, Release, and restore](ci-and-restore.md).

| Property | Default | Effect |
| --- | --- | --- |
| `ContinuousIntegrationBuild` | `true` when a CI provider is detected | `true` turns on CI defaults (locked restore, coverage, test dumps, and the warning gate). |
| `HeadlessTreatWarningsAsErrors` | `true` on CI and in `Release` builds; `false` in local `Debug` builds | Controls compiler and analyzer warnings-as-errors (not `MSBuildTreatWarningsAsErrors`). Set `false` to opt out or `true` to opt in during local `Debug`. |
| `CheckSdkVulnerabilities` | `true` | `false` stops the warnings about an outdated .NET SDK. See [.NET SDK status](ci-and-restore.md#net-sdk-status). |

## Tests

See [Testing](testing.md).

| Property | Default | Effect |
| --- | --- | --- |
| `IsTestHarnessProject` | `false` | `true` marks a shared test library. With `Headless.NET.Sdk.Test`, it also sets `OutputType=Library`, `IsTestProject=false`, and `IsTestingPlatformApplication=false`, even over explicit values. |
| `EnableCodeCoverage` | `true` on CI | `true` collects coverage. |
| `HeadlessCoverageSettingsPath` | The packaged file | The full path of the packaged `default.runsettings`, for tools that run test assemblies directly. |
| `EnableTestDumps` | `true` on CI | `true` writes crash dumps, and hang dumps after 10 minutes. This adds about 0.2 seconds to each run. |
| `MinimumExpectedTests` | `1` | The fewest tests that a run must find. `0` leaves out the argument, but a run with no tests can still fail. |
| `EnableDefaultTestSettings` | `true` | `false` removes every test argument that the SDK adds. |
| `OptimizeTestRun` | `true` | `false` keeps analyzers on while `dotnet test` builds the project. |
| `HeadlessMultiHostTestRuntime` | `false` | `true` sets five garbage collection and JIT options for a test project that starts several application hosts in one process. It has no effect on harness libraries and projects that are not test projects. See [Several hosts in one test process](testing.md#several-hosts-in-one-test-process). |
| `EnableXunitEntryPointDisableWarnings` | `true` when the project references a supported xUnit v3 package | `false` lets analyzers report warnings in the code that xUnit generates. |

## Packages

See [Packaging and runtime defaults](packaging.md).

| Property | Default | Effect |
| --- | --- | --- |
| `HeadlessSymbolFormat` | `embedded`, or `none` for Blazor WebAssembly | Selects `embedded`, `snupkg`, or `none`. |
| `EnablePackageValidation` | `true`, or `false` for .NET tools | Runs Microsoft's package validation. |
| `GenerateSBOM` | `false` | `true` adds an SPDX SBOM to the package. |
| `HeadlessPinProjectReferenceVersions` | `false` | `true` packs each `ProjectReference` as an exact version. |
| `DisableSupportPackageInformation` | `false` | `true` turns off the metadata and symbol defaults. |
| `SearchReadmeFileAbove` | `false` | `true` also looks for the package README in parent directories. |
| `DisableReadme` | `false` | `true` leaves the README out of the package. |
| `HeadlessPackageIconPath` | Unset | The path of an icon outside the project and solution directories. An explicit `PackageIcon` overrides it. |
| `DisablePackageLogo` | `false` | `true` leaves `logo.png` out of the package. |
| `Copyright` | `Copyright © <Company>` | Goes into the assembly and the package. Without a `Company`, it names `Authors`, then the assembly. |
| `CopyrightYearStart` | Unset | Adds this year to the default `Copyright`: `2024` gives `Copyright © <Company> 2024`. |
| `DisableSupportCopyright` | `false` | `true` stops the SDK from generating `Copyright`. |
| `HeadlessSuppressNonPackablePackWarning` | `true` | `false` keeps Microsoft's warning about packing a project that is not packable. |

## Publishing

| Property | Default | Effect |
| --- | --- | --- |
| `PublishAot` | Unset | `true` leaves XML documentation files out of the publish output. The .NET 11 SDK otherwise fails with MSB3030. |
| `IlcGenerateMstatFile`, `IlcGenerateDgmlFile` | `true` | Write the size and dependency reports of a Native AOT publish. They have no effect on other publishes. |
| `HeadlessEnableStrictSystemTextJsonRuntimeDefaults` | `false` | `true` turns on the strict `System.Text.Json` switches for `net9.0` or later. |

## Containers

These defaults apply only to Web projects on GitHub Actions. See [Container images](packaging.md#container-images).

| Property | Default | Effect |
| --- | --- | --- |
| `DisableSupportWebContainer` | `false` | `true` removes every container default. |
| `EnableSdkContainerSupport` | `true` | Turns on the .NET SDK's container targets. |
| `ContainerRegistry` | `ghcr.io` | Sets the registry. |
| `ContainerRepository` | `<owner>/<repository>/<assembly>` | Sets the image repository. |
| `ContainerImageTags` | Depends on the branch | Sets the complete tag list, separated by semicolons. |
| `ContainerImageTagsMainVersionPrefix` | `1.0` | Sets the part before the run number in tags on `main`. |
| `ContainerImageTagsIncludeLatest` | `true` | `false` leaves out the `latest` tag on `main`. |

## Assembly attributes and diagnostics

| Property | Default | Effect |
| --- | --- | --- |
| `HeadlessEmitInternalsVisibleToAttributes` | `true` | `false` removes the [`InternalsVisibleTo` entries](scaffolding.md#internalsvisibleto). |
| `HeadlessEmitClsCompliantAttribute` | `true` | `false` removes `CLSCompliant(false)`, for a project that has its own. |
| `DisableSupportEmbedBinlog` | `false` | `true` keeps configuration files out of binary logs. |

The `HeadlessCopy*`, `HeadlessConfigFilesDir`, and `HeadlessOverwriteConfigFiles` properties are listed under [Configuration files](scaffolding.md#configuration-files).

## Verify

This command prints the value that the project sets for a property. An empty line means that nothing sets it, so the default in the table applies. For a project with several target frameworks, add `-p:TargetFramework=<tfm>`.

```bash
dotnet msbuild App.csproj -getProperty:BannedGuardClauseSymbols
```

# Headless.NET.Sdk

The base Headless MSBuild SDK for libraries, console applications, and shared build policy. It wraps `Microsoft.NET.Sdk`; every satellite package carries this same baseline. It is available to any compatible .NET project and is not specific to Headless Framework.

## Use

All five family consumption modes are supported. Every MSBuild project must set `TargetFramework` explicitly, but Headless does not restrict its value; the selected Microsoft SDK and targeting packs determine compatibility.

```xml
<!-- Project SDK -->
<Project Sdk="Headless.NET.Sdk/x.y.z">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>
</Project>
```

```xml
<!-- Direct PackageReference -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Headless.NET.Sdk" Version="x.y.z" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

```xml
<!-- Additional SDK -->
<Project Sdk="Microsoft.NET.Sdk">
  <Sdk Name="Headless.NET.Sdk" Version="x.y.z" />
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
  </PropertyGroup>
</Project>
```

The additional-SDK form layers Headless over any project SDK, not only Microsoft's. Prefer it to PackageReference for projects such as an Aspire AppHost; the [Additional SDK](https://github.com/xshaheen/headless-sdk#3-additional-sdk) section shows that example.

The version can instead be resolved from `global.json`. .NET 10 or later file-based apps use:

```csharp
#:sdk Headless.NET.Sdk@x.y.z
```

See the repository [consumption-mode reference](https://github.com/xshaheen/headless-sdk#consumption-modes) for feed authentication and `global.json` configuration.

## Contract

- Direct opt-in only: no `buildTransitive` assets are shipped.
- Explicit target frameworks only; Headless does not infer a TFM.
- Mandatory six-package analyzer baseline plus default-on, consumer-configurable general, Newtonsoft.Json, and BCL guard-clause banned APIs.
- VSTHRD103 is off by default because CA1849 reports the same blocking calls. The bundled `vs-threading.SyncMethodsToExcludeFromVSTHRD103.Headless.txt` exclusion list, which skips non-blocking sync calls such as EF Core `Add`/`AddRange`, in-memory stream I/O, and `CancellationTokenSource.Cancel`, takes effect only for a consumer that turns VSTHRD103 back on.
- CI-only compiler, analyzer, nullable, and MSBuild warning escalation.
- CA2000 (undisposed objects) follows one method call in local builds and two in CI and AI-agent builds; a consumer `.editorconfig` sets one depth for all.
- Opt-in analyzer timing reports with `-p:ReportAnalyzer=true`; opt-in SARIF analyzer logs (`HeadlessWriteAnalyzerErrorLog=true`) and build-orchestrator analyzer scoping (`HeadlessAnalyzeProjectsFile=<path>`).
- CI locked restore only when an existing lock file opts the project in.
- Direct and transitive NuGet audit; findings (`NU1901`-`NU1904`) and missing audit data (`NU1900`, `NU1905`) are warnings that never fail a build.
- Extra Headless global usings only when `ImplicitUsings` is enabled and the TFM is compatible with `net8.0`.
- Automatic analyzer profile for .NET 10 or later file-based apps.
- Opt-in SBOM generation with `GenerateSBOM=true`.
- Opt-in exact `[x.y.z]` package dependencies for `ProjectReference` siblings with `HeadlessPinProjectReferenceVersions=true`.
- Local builds leave the commit out (MinVer version, commit id, SourceLink), so a commit alone recompiles nothing and assemblies report `1.0.0`. CI, pack, and publish builds are stamped; `StampVersion=true` stamps any other build, including one followed by `pack --no-build` or `publish --no-build`.
- `Copyright` defaults to `Copyright © <Company>`, with `CopyrightYearStart` appended when set. It carries no build year, so the same commit builds the same binary in any year.
- Embedded symbols by default through `HeadlessSymbolFormat=embedded`.
- Idle thread-pool spinning off in projects with `IsTestProject=true` only; a consumer's own `System.Threading.ThreadPool.UnfairSemaphoreSpinLimit` value wins.
- Targeted removal of the conflicting reference-pack `System.Runtime` facade when `System.Runtime.Experimental` supplies its own facade.

Named quality policies are authoritative. Other supported customization properties are documented in the [main README](https://github.com/xshaheen/headless-sdk).

Direct PackageReference consumers must also follow the main README's restore bootstrap. NuGet
restore never loads package `build` assets, so the package cannot govern restore in this mode; the
limitation does not affect build, pack, or analyzer behavior. A build whose restore settings are
weaker than the bootstrap reports warning `HSDK001`.

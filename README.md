# Headless.NET.Sdk

`Headless.NET.Sdk` is a family of MSBuild SDKs for .NET projects. One line in the project file turns on analyzers, banned-API lists, NuGet audit, warnings as errors on CI, packaging defaults, and Microsoft Testing Platform.

It suits teams that want one strict build policy in every repository and accept that its core rules cannot be turned off. It is a poor fit if you want to choose each analyzer yourself.

> [!IMPORTANT]
> This repository and its packages have no license. The source is public to read, but no one is granted the right to use, modify, or redistribute it. See [License status](#license-status).

## Quick start

You need the .NET 10 SDK or later.

1. Create a class library:

   ```bash
   dotnet new classlib --name Greeter --framework net10.0
   ```

2. Replace the contents of `Greeter/Greeter.csproj`. Use the [latest version](https://www.nuget.org/packages/Headless.NET.Sdk) for `x.y.z`:

   ```xml
   <Project Sdk="Headless.NET.Sdk/x.y.z">
     <PropertyGroup>
       <TargetFramework>net10.0</TargetFramework>
     </PropertyGroup>
   </Project>
   ```

3. Replace the contents of `Greeter/Class1.cs`:

   ```csharp
   namespace Greeter;

   public static class Class1
   {
       public static string Greet(string name)
       {
           ArgumentNullException.ThrowIfNull(name);

           return $"Hello, {name}";
       }
   }
   ```

4. Build the project:

   ```bash
   dotnet build Greeter
   ```

The build succeeds with one warning, RS0030: the SDK bans `ArgumentNullException.ThrowIfNull`. The same warning fails the build on CI. To allow the .NET guard helpers, add this property to the project file:

```xml
<PropertyGroup>
  <BannedGuardClauseSymbols>false</BannedGuardClauseSymbols>
</PropertyGroup>
```

The project now builds without warnings.

## What changes in your build

- **Compiler and analyzer warnings are errors on CI and in Release builds.** Local Debug builds only warn, and `HeadlessTreatWarningsAsErrors` lets any project opt out or opt in. See [CI, Release, and restore](docs/llms/ci-and-restore.md).
- **Six analyzer packages and every .NET analyzer category run.** You can change the severity of a rule in your `.editorconfig`, but you cannot remove the packages. See [Analyzers and banned APIs](docs/llms/analyzers.md).
- **Some common APIs are banned.** The lists cover error-prone .NET APIs such as `DateTime.Now`, all of Newtonsoft.Json, and the .NET guard helpers. The guard message suggests `Headless.Checks`, which also has no license. You can turn off each list.
- **Restore audits every dependency.** Vulnerabilities appear as warnings and never fail the build by default.
- **Console executables pack as .NET tools, and executables other than web apps run on a newer major runtime when theirs is missing.** Set `PackAsTool` or `RollForward` to change that. See [Packaging and runtime defaults](docs/llms/packaging.md).
- **Conventional test projects can see internals.** `Greeter` exposes its internals to `Greeter.Tests.Unit` and three similar names. See [Scaffolding and assembly metadata](docs/llms/scaffolding.md).

[Properties](docs/llms/properties.md) lists every supported setting and its default.

## Choose a package

| Package | Use it for | Builds on |
| --- | --- | --- |
| [`Headless.NET.Sdk`](src/Headless.NET.Sdk/README.md) | Libraries and console apps | `Microsoft.NET.Sdk` |
| [`Headless.NET.Sdk.Web`](src/Headless.NET.Sdk.Web/README.md) | ASP.NET Core apps and APIs | `Microsoft.NET.Sdk.Web` |
| [`Headless.NET.Sdk.Test`](src/Headless.NET.Sdk.Test/README.md) | Microsoft Testing Platform tests | `Microsoft.NET.Sdk` |
| [`Headless.NET.Sdk.Razor`](src/Headless.NET.Sdk.Razor/README.md) | Razor class libraries | `Microsoft.NET.Sdk.Razor` |
| [`Headless.NET.Sdk.BlazorWebAssembly`](src/Headless.NET.Sdk.BlazorWebAssembly/README.md) | Blazor WebAssembly apps | `Microsoft.NET.Sdk.BlazorWebAssembly` |
| [`Headless.NET.Sdk.WindowsDesktop`](src/Headless.NET.Sdk.WindowsDesktop/README.md) | WPF and Windows Forms apps | `Microsoft.NET.Sdk.WindowsDesktop` |

Each package contains the whole baseline, so a project needs only one of them.

## Consumption modes

<!-- Published packages and the HSDK001 warning link to the anchors below. Keep them. -->
<a id="1-packagereference"></a><a id="3-additional-sdk"></a>

| Mode | Use it when |
| --- | --- |
| [Project SDK](docs/llms/consumption-modes.md#project-sdk) | You start a project or can change its `Sdk` attribute. Prefer this mode. |
| [`global.json` SDK](docs/llms/consumption-modes.md#globaljson-sdk) | Several projects share one version. |
| [Additional SDK](docs/llms/consumption-modes.md#additional-sdk) | The project already uses another SDK that you want to keep. |
| [PackageReference](docs/llms/consumption-modes.md#packagereference) | You cannot change the project's SDK. This mode needs extra restore settings. |
| [File-based app](docs/llms/consumption-modes.md#file-based-app) | You run a single `.cs` file with the .NET 10 SDK or later. |

## Support contract

- The packages are tested with the .NET 10 and .NET 11 SDKs. The .NET SDK that you select decides which target frameworks build.
- Every project must set its target framework.
- All five consumption modes get the same build, pack, and analyzer policy. PackageReference also needs the [restore bootstrap](docs/llms/consumption-modes.md#restore-bootstrap).
- A package affects only the project that references it. The packages contain no `buildTransitive` assets.
- Single-target and multi-target projects are both supported.
- Quality policies are mandatory, except where [Properties](docs/llms/properties.md) documents a setting. A local Debug build may skip analyzers; CI, Release, and warning-gated builds always run them, except in [the runner that BenchmarkDotNet generates](docs/llms/ci-and-restore.md#benchmarkdotnet-runner).

## Use it with AI agents

`Headless.NET.Sdk` shares one agent guide with the rest of the Headless family. Copy [this block](https://github.com/xshaheen/headless-framework#using-headless-with-ai-agents) into the `AGENTS.md` or `CLAUDE.md` of your repository. It sends the agent to an index that links to the pages below.

## Reference

- [Agent guide: tasks and rules](docs/llms/index.md)
- [Consumption modes](docs/llms/consumption-modes.md)
- [Properties](docs/llms/properties.md)
- [Analyzers and banned APIs](docs/llms/analyzers.md)
- [CI, Release, and restore](docs/llms/ci-and-restore.md)
- [Testing](docs/llms/testing.md) <a id="idle-thread-pool-workers-in-test-hosts"></a>
- [Packaging and runtime defaults](docs/llms/packaging.md)
- [Scaffolding and assembly metadata](docs/llms/scaffolding.md)
- [Release notes](https://github.com/xshaheen/headless-sdk/releases)
- [Build and publish this repository](CONTRIBUTING.md)

## License status

No license has been selected, and copyright is reserved. Public source and public packages do not by themselves grant the right to use, modify, or redistribute them.

# Headless.NET.Sdk.Test

`Headless.NET.Sdk.Test` is an MSBuild SDK for test projects that run on Microsoft Testing Platform. It builds on `Microsoft.NET.Sdk` and does not support VSTest. It has the complete Headless baseline: analyzers, banned APIs, NuGet audit, warnings as errors on CI, and packaging defaults. It does not need the `Headless.NET.Sdk` package. It works in any compatible .NET project.

## Use

Use the package version for `x.y.z`. The project chooses its own test framework. This one uses xUnit v3:

```xml
<Project Sdk="Headless.NET.Sdk.Test/x.y.z">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="xunit.v3.mtp-v2" Version="4.0.4" />
  </ItemGroup>
</Project>
```

`global.json` must also select the test runner, beside any `sdk` entry:

```json
{
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

Without that entry, `dotnet test` uses VSTest and the project rejects the run.

### PackageReference

With a PackageReference, the project must set `OutputType`, because NuGet restore cannot see the package's default:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Headless.NET.Sdk.Test" Version="x.y.z" PrivateAssets="all" />
    <PackageReference Include="xunit.v3.mtp-v2" Version="4.0.4" />
  </ItemGroup>
</Project>
```

This mode also needs the [restore bootstrap](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/consumption-modes.md#restore-bootstrap).

## Test defaults

- The project is an executable test host. It is not packed or published.
- Every run writes a TRX report and fails if it finds no tests.
- Coverage is on in CI builds. Crash and hang dumps are on in CI and AI-agent builds.
- The SDK sets the versions of the TRX, coverage, crash dump, hang dump, retry, and hot reload extensions.
- Analyzer rules that do not suit test code are off or relaxed.
- Idle thread-pool workers sleep at once. This saves CPU but affects tests that measure latency.
- `HeadlessMultiHostTestRuntime=true` tunes a test process that starts several application hosts. It is off by default.

[Testing](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/testing.md) explains these defaults, [several hosts in one process](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/testing.md#several-hosts-in-one-test-process), test harness libraries, and coverage for tools that run test assemblies directly.

## More information

- [Consumption modes](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/consumption-modes.md), including `global.json`, additional SDK, PackageReference, and file-based apps
- [Properties](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/properties.md)
- [Analyzers and banned APIs](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/analyzers.md)
- [CI, restore, and AI-agent builds](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/ci-and-restore.md)

## License

This package has no license. The source is public to read, but no one is granted the right to use, modify, or redistribute it.

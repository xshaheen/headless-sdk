# Testing

`Headless.NET.Sdk.Test` supports Microsoft Testing Platform only. It does not add `Microsoft.NET.Test.Sdk` or support VSTest.

## Agent rules

- Do not add `Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`, or `coverlet.collector`. They belong to VSTest.
- Do not reference the TRX, coverage, dump, retry, or hot-reload extension. The SDK supplies them.
- Set `IsTestHarnessProject=true` on a shared test library. Do not turn off its test properties one at a time.
- Set `HeadlessMultiHostTestRuntime=true` only on a test project that starts several application hosts in one process. Do not set it for a whole repository.

## Test project

The project chooses its own test framework. This one uses xUnit v3:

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

The .NET 10 and .NET 11 SDKs also need this entry in `global.json`, beside any `sdk` entry:

```json
{
  "test": {
    "runner": "Microsoft.Testing.Platform"
  }
}
```

Without it, `dotnet test` uses VSTest and the test project rejects the run. The requirement comes from the .NET SDK that runs the command, not from the project's target framework. On the .NET 11 SDK, the `DOTNET_TEST_RUNNER` environment variable overrides the entry for one session.

## Defaults

| Property | Value |
| --- | --- |
| `OutputType` | `Exe`. In PackageReference mode, the project must set it. |
| `IsTestProject` | `true` |
| `IsPackable`, `IsPublishable` | `false` |

The SDK references six test extensions and sets their versions:

| Extension | When it runs |
| --- | --- |
| TRX report | Every run |
| Code coverage | On CI, or with `EnableCodeCoverage=true` |
| Crash dump, hang dump | On CI and in AI-agent builds, or with `EnableTestDumps=true` |
| Retry, hot reload | When the command line asks for them |

A run fails if it finds fewer tests than `MinimumExpectedTests`, which defaults to `1`. A repository that uses Central Package Management must not add a `PackageVersion` entry for these extensions, or restore fails with NU1009.

## Test harness libraries

`IsTestHarnessProject=true` marks a library that test projects share and that contains no tests. The project gets the test analyzer settings and builds as a library, and `dotnet test` skips it.

A harness that uses xUnit references `xunit.v3.extensibility.core`. The `xunit.v3` and `xunit.v3.mtp-*` packages fail any build that is not an executable.

## Coverage settings

The package contains the coverage settings file, `configurations/default.runsettings`. `HeadlessCoverageSettingsPath` holds its full path. With `EnableCodeCoverage=true`, a test run gets `--coverage` and `--coverage-settings` with that path.

`dotnet test --test-modules` runs built assemblies without reading the project, so it does not get those arguments. The first command below prints the path, and the second command uses it:

```bash
dotnet msbuild tests/MyProject.Tests/MyProject.Tests.csproj -getProperty:HeadlessCoverageSettingsPath -nologo -v:quiet
dotnet test --test-modules 'tests/**/bin/Release/**/*.Tests.dll' --root-directory "$PWD" --minimum-expected-tests 1 --coverage --coverage-settings "<path from the first command>"
```

On Linux and macOS, a build without `EnableCodeCoverage=true` leaves the native coverage profilers out of the output, which saves about 43 MB for each test project. Coverage still works on such a build, because the packaged settings do not use those profilers there. Windows builds always include them.

## Idle thread-pool workers

A .NET thread-pool worker that runs out of work spins briefly before it sleeps. Test hosts go idle often, and the spinning uses CPU. Projects with `IsTestProject=true` therefore set `System.Threading.ThreadPool.UnfairSemaphoreSpinLimit` to `0`, and an idle worker sleeps at once.

Workers then wake more slowly, so a test that measures latency or throughput reports worse numbers than production code would. Such a project can set its own value. The runtime default is `70` on .NET 10 and `1024` on .NET 11:

```xml
<ItemGroup>
  <RuntimeHostConfigurationOption Include="System.Threading.ThreadPool.UnfairSemaphoreSpinLimit" Value="70" />
</ItemGroup>
```

A value in the project, `Directory.Build.props`, `Directory.Build.targets`, or `runtimeconfig.template.json` overrides the SDK. Test harness libraries and all other projects keep the runtime default.

## Several hosts in one test process

An integration suite can start one application host for each parallel test collection. The .NET defaults suit such a process badly. The workstation garbage collector stops all the hosts at once, and often. The runtime also optimizes a hot method only after 100 ms in which no new method runs, and several hosts rarely leave such a pause.

This property, which is off by default, selects better settings:

```xml
<PropertyGroup>
  <HeadlessMultiHostTestRuntime>true</HeadlessMultiHostTestRuntime>
</PropertyGroup>
```

It adds these options to the built `runtimeconfig.json` of a project with `IsTestProject=true`. The .NET 8, 9, 10, and 11 runtimes read all five.

| Option | Value | Reason |
| --- | --- | --- |
| `System.GC.Server` | `true` | Gives shorter pauses for all hosts. |
| `System.GC.HeapCount` | `4` | Uses less memory than one heap for each processor. |
| `System.GC.NoAffinitize` | `true` | Stops a fixed heap count from pinning the collector to the first four processors, where a second test run would pin its own. |
| `System.Runtime.TieredCompilation.CallCountingDelayMs` | `0` | Counts calls from the start, without waiting for a pause. |
| `System.Runtime.TieredCompilation.CallCountThreshold` | `100` | Does not recompile code that a test calls only a few dozen times. The runtime default is `30`. |

**When to use it.** Two suites with several hosts in one process were measured on macOS with .NET 10:

- Server garbage collection with four heaps cut the total pause of one full suite from 45.5 to 3.2 seconds. Its peak memory rose from 2.5 to 3.2 GB. Each figure is from one run.
- The two tiered-compilation options cut the median CPU time of the other suite's test process from 589 to 453 seconds. The runs ranged from 559 to 625 seconds before and from 369 to 558 after, and not all of them were paired.

A repository of many single-host test projects gained nothing from the call-counting delay. The effect on Linux is not measured. The extra memory multiplies when many test projects run at once, so measure your own suite before you keep the property.

**Change one option.** Your own value wins for each option, and the others keep the values above. Set it in the project, `Directory.Build.props`, `Directory.Build.targets`, or `runtimeconfig.template.json`:

```xml
<PropertyGroup>
  <ServerGarbageCollection>false</ServerGarbageCollection>
</PropertyGroup>

<ItemGroup>
  <RuntimeHostConfigurationOption Include="System.GC.HeapCount" Value="8" />
</ItemGroup>
```

Use the `ServerGarbageCollection` property for `System.GC.Server` in a Web project. The Web SDK already sets that property to `true`, and .NET lets the property override both a `System.GC.Server` item and the template.

## Verify

Run `dotnet test`. The summary must count at least one test. A run that finds none fails, so a missing test adapter cannot pass unnoticed.

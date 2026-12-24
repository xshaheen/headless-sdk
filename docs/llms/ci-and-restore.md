# CI, restore, and AI-agent builds

## Agent rules

- Do not set `HeadlessIsLlmContext=false` or `ContinuousIntegrationBuild=false` to get past an error. Fix the warning behind it.
- When you change a package reference in a repository that has lock files, restore and commit every changed `packages.lock.json`. CI rejects a stale one.
- Treat an NU1901 to NU1904 warning as a finding to report or to fix with an upgrade. Do not suppress it.

## CI builds

The SDK detects common CI providers from their environment variables. `ContinuousIntegrationBuild=true` turns on the same behavior anywhere else.

On CI, compiler, nullable, analyzer, and MSBuild warnings are errors. A project cannot turn this off. These warnings are the exceptions:

- Most NuGet warnings from restore, pack, package signing, and audit, such as NU1603 and NU1903. [`SupportNuGetWarningPolicy.props`](../../src/Headless.NET.Sdk/build/SupportNuGetWarningPolicy.props) lists every code.
- NETSDK1138, which reports a target framework that is out of support.
- NETSDK1238 to NETSDK1240, which report on the installed .NET SDK. See [.NET SDK status](#net-sdk-status).
- CS8604 in test projects, because tests pass null on purpose to check argument validation.

## AI-agent builds

The SDK also detects AI coding agents, including Claude Code, Codex CLI, Cursor, GitHub Copilot, Gemini CLI, Windsurf, Zed, Cline, and Aider. Warnings are errors in those builds too, so that an agent fixes them before it finishes.

An agent build is not a CI build. It does not turn on locked restore or code coverage. Test projects do write crash and hang dumps, because no one is watching to attach a debugger.

| Setting | Effect |
| --- | --- |
| `HeadlessIsLlmContext=false` | Turns off both the warning gate and the dumps |
| `HeadlessIsLlmContext=true` | Turns on both, without a detected agent |
| `EnableTestDumps=false` | Keeps the warning gate and turns off the dumps |

`HeadlessIsLlmContext` can be set in `Directory.Build.props` or in the project file.

## NuGet audit

NuGet audit is always on, for direct and transitive dependencies and for every severity (`NuGetAuditMode=all`, `NuGetAuditLevel=low`). In PackageReference mode, the [restore bootstrap](consumption-modes.md#restore-bootstrap) supplies these settings.

| Code | Meaning |
| --- | --- |
| NU1901 to NU1904 | A known vulnerability of low, moderate, high, or critical severity |
| NU1900, NU1905 | Audit data is missing |

These stay warnings in every build. A finding depends on the advisory database, not on the change being built, so an error would fail unrelated pull requests on the day an advisory is published. A project can still make chosen codes fail the build:

```xml
<PropertyGroup>
  <WarningsAsErrors>$(WarningsAsErrors);NU1903;NU1904</WarningsAsErrors>
</PropertyGroup>
```

## .NET SDK status

With .NET SDK 11 or later, a build warns when the SDK that runs it needs an update (`CheckSdkVulnerabilities=true`).

| Code | Meaning | Fix |
| --- | --- | --- |
| NETSDK1238 | The SDK has known vulnerabilities. The message lists the CVEs | Install the version the message names, and raise the `global.json` pin |
| NETSDK1239 | The SDK is out of support | Move to a supported .NET version |
| NETSDK1240 | The SDK's feature band gets no more releases | Move to the version the message names |

These stay warnings in every build, also with `TreatWarningsAsErrors=true`. Like an audit finding, they depend on what was published since, not on the change being built. Every project in the solution repeats the warning.

The build reads the status from a file that the `dotnet` command refreshes in the background, at most once a day. The first build on a new machine, such as a hosted CI runner, therefore reports nothing.

`CheckSdkVulnerabilities=false` turns the check off for a project. The environment variable `DOTNET_SDK_VULNERABILITY_CHECK_DISABLE=true` turns it off for a machine, the download included.

## Locked restore

On CI, a project that has a `packages.lock.json` restores in locked mode. `NuGetLockFilePath` can name a different lock file. A project without a lock file restores normally.

## Commit stamp in local builds

A local build leaves the commit out of the assembly. The MinVer version, the commit id in `AssemblyInformationalVersion`, and the SourceLink file change with every commit, and each change would recompile every project. A local assembly therefore reports version `1.0.0`, or the `Version` that the project sets, and its symbols point at local files.

These builds are always stamped:

- CI builds
- `dotnet pack` and `dotnet publish`
- Builds with `GeneratePackageOnBuild=true` or `DeployOnBuild=true`
- Builds with `StampVersion=true`

The SDK cannot detect that the output of these commands ships, so they need `StampVersion=true`:

- A local `dotnet build` that `dotnet pack --no-build` or `dotnet publish --no-build` follows. The property goes on the build command. Without it, the shipped assemblies report `1.0.0`.
- `msbuild -t:Pack` and `msbuild -t:Publish`.
- A local build where only one project sets `GeneratePackageOnBuild=true`. The property goes in `Directory.Build.props`, so that the referenced projects see it too.

A project's own `MinVerSkip`, `IncludeSourceRevisionInInformationalVersion`, and `EnableSourceLink` values override this behavior, and `MinVerVersionOverride` still applies. In [additional SDK](consumption-modes.md#additional-sdk) mode, `EnableSourceLink=true` works only in the project file. Other versioning tools, such as Nerdbank.GitVersioning, are not affected.

## Verify

This command applies the CI policy on your machine:

```bash
dotnet build --no-incremental -p:ContinuousIntegrationBuild=true
```

The build must report no errors.

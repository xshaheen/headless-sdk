# Analyzers and banned APIs

The SDK turns on nullable reference types, implicit usings, the latest C# version, deterministic output, and code-style enforcement. It sets `AnalysisLevel=latest-all`, which enables every .NET analyzer category.

## Agent rules

- Change a severity in the repository's `.editorconfig`, not with `NoWarn` and not by removing a package.
- Suppress a single false positive with `#pragma warning disable` and write the reason on that line.
- Do not copy the SDK's severities into `.editorconfig`. A copied line keeps its old value after an upgrade.

## Analyzer packages

Every project gets these six packages as private, implicit references:

- `Meziantou.Analyzer`
- `Microsoft.CodeAnalysis.BannedApiAnalyzers`
- `AsyncFixer`
- `Microsoft.VisualStudio.Threading.Analyzers`
- `SmartAnalyzers.MultithreadingAnalyzer`
- `ErrorProne.NET.CoreAnalyzers`

The SDK sets their versions. A repository that uses Central Package Management must not add a `PackageVersion` entry for any of them. In the SDK modes, such an entry fails with NU1009. In PackageReference mode, a version that differs from the SDK's fails restore.

A project whose `PackageId` is `Meziantou.Analyzer` does not get that one package, so that it does not depend on itself.

The SDK adds no formatting analyzers. Its rules assume that CSharpier formats the code.

## Rule severities

The SDK injects its severities as analyzer configuration files. A line in your own `.editorconfig` overrides them, so an SDK upgrade cannot change a rule that you set there.

Each kind of defect is reported by one rule. Where packages overlap, the SDK keeps the rule that catches more cases or has a code fix, and turns off the others:

| Reported by | Covers | Turned off |
| --- | --- | --- |
| CA1849 | Blocking calls in async code | VSTHRD103, AsyncFixer02, MA0042 |
| MA0001, MA0011, MA0074 | Culture and comparison defaults | CA1304, CA1305, CA1307, CA1309, CA1310, CA1311 |
| CA2025, MA0100 | Unawaited tasks inside `using` scopes | AsyncFixer04 |
| CA2259 | `[ThreadStatic]` on instance fields | VSTHRD116 |

These rules are also off or reduced:

| Rules | Setting | Reason |
| --- | --- | --- |
| VSTHRD001, 004, 010, 011, 012, 102, 106, 108, 109, 112, 113, 115 | Off | They apply to Visual Studio extensions that use `JoinableTaskFactory`. |
| CA3001–CA3012 | Off | They cover WebForms and MVC on .NET Framework. |
| CA2300–CA2322 | Off | They cover obsolete .NET Framework 4.x deserializers. |
| CA1510–CA1513 | Off while the guard-clause list is active | They recommend the helpers that the list bans. |
| VSTHRD002 | Suggestion | Most synchronous waits it finds are deliberate. |
| CA2000, CA5390, CA5403 | Off in test and test-harness projects | Their data-flow analysis is slow. A real key or certificate committed in test code is therefore not reported. |

The comment beside each `none` entry in [`Headless.NET.Sdk.Analyzers.editorconfig`](../../src/Headless.NET.Sdk/configurations/Headless.NET.Sdk.Analyzers.editorconfig) gives the reason or the rule that replaces it.

### CA2000 call depth

CA2000 follows a disposable object through a chain of method calls. The analyzer's default depth is three. The SDK uses a shorter search, because this rule is one of the slowest:

| Build | Depth |
| --- | --- |
| Local Debug build, editor | 1 |
| CI, Release, or warning-gated build | 2 |

A leak behind two factory methods therefore appears first on CI. The command under [Verify](ci-and-restore.md#verify) on the CI page shows it on your machine. A leak behind a longer chain is not reported. These `.editorconfig` lines restore the analyzer's default in every build:

```ini
[*.cs]
dotnet_code_quality.CA2000.max_interprocedural_method_call_chain = 3
dotnet_code_quality.CA2000.max_interprocedural_lambda_or_local_function_call_chain = 3
```

### VSTHRD103 exclusions

For projects that turn VSTHRD103 back on, the SDK ships `vs-threading.SyncMethodsToExcludeFromVSTHRD103.Headless.txt`. The file excludes synchronous calls that do no I/O and do not block:

- Entity Framework Core `Add`, `AddRange`, and `IDbContextFactory.CreateDbContext`
- `MemoryStream`, `StringReader`, and `StringWriter` operations
- `CancellationTokenSource.Cancel` and `Timer.Dispose`
- xUnit and NUnit assertions over synchronous delegates

The analyzer merges every additional file that matches `vs-threading.SyncMethodsToExcludeFromVSTHRD103*.txt`. CA1849 has no exclusion list.

## Banned APIs

Three lists are on by default. A banned call reports RS0030.

| List | Bans | Turn it off with |
| --- | --- | --- |
| [General](../../src/Headless.NET.Sdk/configurations/BannedSymbols.txt) | Error-prone .NET APIs, such as `DateTime.Now` | `IncludeDefaultBannedSymbols=false` |
| [Newtonsoft.Json](../../src/Headless.NET.Sdk/configurations/BannedSymbols.NewtonsoftJson.txt) | Newtonsoft.Json APIs | `BannedNewtonsoftJsonSymbols=false` |
| [Guard clauses](../../src/Headless.NET.Sdk/configurations/BannedSymbols.GuardClauses.txt) | `ArgumentNullException.ThrowIfNull`, `ArgumentException.ThrowIfNullOrEmpty` and `ThrowIfNullOrWhiteSpace`, every `ArgumentOutOfRangeException.ThrowIf*`, and `ObjectDisposedException.ThrowIf` | `BannedGuardClauseSymbols=false` |

`DisableSupportBannedSymbols=true` turns off all three. The analyzer package stays, so a project can still use its own lists.

The guard-clause messages suggest `Argument.*` and `Ensure.*` from the `Headless.Checks` package. That package has no license either.

## Global usings

When `ImplicitUsings` is `enable` or `true` and the target framework is `net8.0` or later, the SDK adds these namespaces to Microsoft's set:

- `System.Collections.Frozen`
- `System.Collections.Immutable`
- `System.Diagnostics.CodeAnalysis`
- `System.Globalization`
- `System.Text`
- `System.Text.Json`
- `System.Text.Json.Serialization`

`ImplicitUsings=disable` removes both sets.

## Faster local builds

Analyzers take about 40% of compile time on a typical library. This property skips them in local builds, while the editor still reports findings:

```xml
<PropertyGroup>
  <RunAnalyzersDuringBuild>false</RunAnalyzersDuringBuild>
</PropertyGroup>
```

The property belongs in `Directory.Build.props` or in a file that it imports. CI, Release, and warning-gated builds set it back to `true`. A global property (`-p:` or `Directory.Build.rsp`) overrides that, so those builds would skip analyzers too.

When the setting changes, the project recompiles and its analyzers run, so a skipped build does not hide findings from the next one.

Editor analysis is fastest when it covers only open files. That is the default in Visual Studio and in VS Code (`dotnet.backgroundAnalysis.analyzerDiagnosticsScope`). In Rider, the matching choice is to leave solution-wide analysis off.

## Verify

Rebuild without the incremental check, so that every analyzer runs again:

```bash
dotnet build --no-incremental
```

The change is done when the build reports no warnings and no errors.

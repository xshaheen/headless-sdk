# Build and test reference

What each proof target runs, and the traps in local packing, analyzer configuration, and version pins. [AGENTS.md](../../AGENTS.md#build-and-test) says which target to run when.

## Proof targets

- **`make verify`** runs the CI sequence: restore, `--no-incremental` build, pack, then the full suite, which takes minutes. It writes `artifacts/proof/<run>/summary.md`. State its result in the PR's Test section by behavior; never paste it.
- **`make test-failed`** reruns, through `make test-class`, only the classes that failed in the last `make verify`, against its packages; it refuses when `src/` changed since that pack.
- **`make verify-affected`** is the gate to run once, on the final head, before you publish. It runs `make check`: `format-check`, `test-static`, then `verify`. The repo has one solution and one test project, so there is no narrower affected scope.
- **`make prove TEST='*method*' [BASE=origin/main]`** is a fix's regression proof: it runs the tests TEST selects on the merge base, with this checkout's changed test files copied in, then here, and passes only when they fail there and pass here. The PR's Test section names that test by the behavior it holds and says it fails on the base. Read the base log's tail: a base too old for the installed SDK (`global.json` disables roll-forward) also fails, for a reason that is not the bug.

## Consumer SDK version

**`HEADLESS_CONSUMER_SDK_VERSION=<version>`** picks the SDK that every throwaway consumer project builds with. The repository pins SDK 11 in `global.json` and builds and packs with it, but the consumer suite also has to pass on SDK 10, so CI runs each shard once unset (the pinned SDK) and once with `10.0.100`. Set it for any `make test-class` or `make verify` run: the fixture writes a `global.json` into each consumer with that version and `rollForward: latestFeature`, so the matching SDK must be installed. Tests that need a newer SDK than the one selected, such as the `net11.0` consumers, skip themselves with `Assert.SkipUnless`. A test that writes its own consumer `global.json` splices in `TestRepository.ConsumerSdkPinJson`; one that copies the repository's takes `TestRepository.ConsumerSdkVersion`, so neither hardcodes a version.

## Local packs

**Local packs need a unique version.** The integration fixture refuses a package version that already exists in `~/.nuget/packages`, because the cached copy would shadow the packages under test. The Makefile packs as `0.0.0-local.<unix-time>`. When you pack by hand, pass `-p:MinVerVersionOverride=<x.y.z>-local.<n>`.

## Formatting

**The build fails on unformatted C#.** `CSharpier.MSBuild` reports `Was not formatted` as a build error and does not fix the file. Run `dotnet tool restore`, then `dotnet csharpier format <path>`. After `make hooks`, the pre-commit hook formats staged C# files and the pre-push hook checks the C# files changed against upstream; neither builds. Keep the CSharpier version in `dotnet-tools.json` equal to the `CSharpier.MSBuild` version in `Directory.Packages.props`.

## Analyzer severities

**Severities live only in the injected configs.** Edit `Headless.NET.Sdk.Analyzers.editorconfig` or `Headless.NET.Sdk.Tests.editorconfig`; each keeps one section per analyzer family with rules sorted by ID. The compiler and ReSharper's `jb inspectcode` both read them. `configurations/editorconfig.txt` is an editor-only scaffold, because a consumer `.editorconfig` outranks the SDK and a copied severity would pin that repository to the SDK version it was copied from. `editorconfig_scaffold_should_not_carry_analyzer_settings` fails if one is added. This repository's own root `.editorconfig` is generated from those files by `make sync-editorconfig`, because its projects use plain `Microsoft.NET.Sdk`; rerun it after editing a shipped config, or `root_editorconfig_should_match_the_injected_configs` fails.

## Version pins

**Version pins move together.** A tool or analyzer version appears in `Directory.Packages.props`, in the shipped props that expose it, and in `tests/Headless.NET.Sdk.TestToolVersions.Anchor`. The anchor exists only so that Dependabot opens bump PRs. `VersionConsistencyTests` fails when the three disagree.

## Time in tests

**Tests never wait on time.** `tests/BannedSymbols.Tests.txt` bans sleeps, `Task.Delay`, `Stopwatch`, and clock reads in test code (RS0030, an error); banned APIs inside a consumer-source string are not test code and are unaffected. A line that truly depends on real time suppresses RS0030 with the reason on the pragma: `#pragma warning disable RS0030 // wall-clock: <why>` or `// real-wait: <why>`. `TestDisciplineTests` (in `make test-static`) fails on a suppression without one, on an unconditional skip that names no issue (`#123` or a URL), and on a `Timeout` on `[Fact]` or `[Theory]`. A platform skip uses `Assert.SkipUnless(<capability>, <why>)`.

## Consumer package cache

Consumer builds in the suite share one NuGet HTTP cache (`Headless.NET.Sdk.Tests/nuget-http-cache` under the temp folder, kept across runs) and restore into their own packages folders. Delete that folder to make the next run fetch from nuget.org cold.

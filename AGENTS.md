# Repository Guidelines

## What this repository is

**headless-sdk** builds the Headless MSBuild SDK family: `Headless.NET.Sdk` plus its `.Web`, `.Test`, `.Razor`, `.BlazorWebAssembly`, and `.WindowsDesktop` satellites. The packages ship no compiled code, only MSBuild props and targets, injected analyzer configs, banned-symbol lists, and scaffold files. Any .NET repository can consume them. headless-framework is one consumer: it pins a version in `global.json`, so a change here reaches it only after a release and a pin bump.

The product is the consumer contract, and the README's **Support contract** section is its source of truth. `docs/llms/` holds the detail behind it, one page per topic. Read both before you change anything under `src/`. Two consequences guide most decisions:

- **Every consumption mode is first-class.** A change must behave the same under PackageReference and MSBuild-SDK consumption, in single- and multi-targeting builds, and for every satellite. Prove it with a consumer-build test, not by reading the targets.
- **Policies are not consumer knobs.** Analyzer infrastructure and quality gates stay on. Add an opt-out only where `docs/llms/properties.md` already documents one, such as `HeadlessTreatWarningsAsErrors` and the banned-symbol lists. The local inner-loop switches `RunAnalyzersDuringBuild` and `RunAnalyzersDuringLiveAnalysis` are honored only in local Debug builds without the warning gate; CI, Release, and warning-gated builds force them back on.

## Where a change lands

- `src/Headless.NET.Sdk/build` and `configurations` are packed into every satellite (`src/_shared/Headless.NET.Sdk.Satellite.nuspec`). One edit there changes all six packages.
- `src/_shared` owns satellite packaging and metadata. A satellite's own `build/` and `sdk/` folders hold only its project-type wrapper.
- `tests/Headless.NET.Sdk.Tests.Integrations` is the only test project. Most tests pack the six packages and build throwaway consumer projects against them.

## Hit every surface

A change that works in the one consumer build you tried is often wrong in the others. Before calling a change done, say which of these it touches and what you decided for each, even "not supported here":

- **Consumption modes.** PackageReference, project SDK (`Sdk="..."`), additional SDK (`<Sdk Name>`), `global.json` SDK resolution, and .NET 10 file-based apps (`#:sdk`); the project modes in both single- and multi-targeting builds.
- **Satellites.** `Headless.NET.Sdk` and its `.Web`, `.Test`, `.Razor`, `.BlazorWebAssembly`, and `.WindowsDesktop` satellites. A shared `build/` or `configurations/` edit reaches all six.
- **Props and targets.** The project can override a property set in props; one set in targets overrides the project. Design-time builds evaluate them too.
- **Shipped policy files.** Severities in the injected editorconfigs (plus the regenerated root `.editorconfig` and `AnalyzerRulesAtPackageDefaults.txt`), the `BannedSymbols*.txt` lists and their opt-out properties, and the scaffold templates.
- **Build contexts.** Local Debug, Release (`Configuration=Release`), and CI (`ContinuousIntegrationBuild`: warnings as errors via `HeadlessTreatWarningsAsErrors`, locked restore, coverage, test dumps).
- **Platforms.** Linux shards, Windows smoke (`WindowsDesktop`), and macOS smoke, which runs only in Publish.
- **Docs.** The README's Support contract, the matching page in `docs/llms/`, and the package README of each satellite touched. See [Documentation](#documentation).

## Build and test

Use the `make` targets; `make help` lists them. A fresh clone or worktree needs `make bootstrap` (tools, restore, hooks); `make doctor` names any missing prerequisite with its fix.

| When | Run |
| --- | --- |
| After an edit | `make build` (incremental; run `make restore` after a package change) |
| After an edit to a config file or a version pin | `make test-static`, which takes seconds |
| In the loop | `make test-class CLASS='*Name*'`, against the packages from the last `make verify` |
| After any edit under `src/` | `make verify` first, because the packages that `make test-class` uses are stale |
| After a narrow fix to a failed `make verify` | `make test-failed`; it refuses when `src/` changed since that pack |
| To prove a bug fix | `make prove TEST='*method*'` (fails on the merge base, passes here) |
| Once, on the final head, before you publish | `make verify-affected`, the full gate; this repository has no narrower affected scope |

The suite must pass on two consumer SDKs: CI runs each shard on the SDK that `global.json` pins and again with `HEADLESS_CONSUMER_SDK_VERSION=10.0.100`.

## Rules the code does not state

- **Local packs need a unique version.** A version already in `~/.nuget/packages` would shadow the packages under test, so the fixture refuses it. When you pack by hand, pass `-p:MinVerVersionOverride=<x.y.z>-local.<n>`.
- **The build fails on unformatted C#** and does not fix it. Run `dotnet csharpier format <path>`.
- **The SDK's own projects use plain `Microsoft.NET.Sdk`.** `Headless.NET.Sdk` policy targets are product behavior covered by the integration tests and do not apply to this repository's own projects.
- **Severities live only in the injected configs,** `Headless.NET.Sdk.Analyzers.editorconfig` and `Headless.NET.Sdk.Tests.editorconfig`, one section per analyzer family with rules sorted by ID. Never copy one into the scaffold `configurations/editorconfig.txt`. After an edit, run `make sync-editorconfig` to regenerate the root `.editorconfig`.
- **Version pins move together:** `Directory.Packages.props`, the shipped props that expose the version, and `tests/Headless.NET.Sdk.TestToolVersions.Anchor`.
- **Test names** use `should_{action}_{expected}_when_{condition}`.
- **Tests never wait on time.** Sleeps, `Task.Delay`, `Stopwatch`, and clock reads are build errors in test code. A line that truly needs real time suppresses RS0030 with `// wall-clock: <why>` or `// real-wait: <why>` on the pragma.
- **CI always reports `final-status`.** Never add a workflow-level `paths` filter to `ci.yml`: the skipped workflow would never report the check that `main` requires.
- **Publishing is external and irreversible.** Push a tag or create a release only when explicitly asked.

Before acting on any task below, read its reference:

| Before you | Read |
| --- | --- |
| Read a `make prove` base log, select a consumer SDK, or write a test that creates a consumer `global.json` | [Build and test](docs/contributing/build-and-test.md) |
| Change an analyzer severity, a version pin, or a test's use of real time | [Build and test](docs/contributing/build-and-test.md#analyzer-severities) |
| Change a workflow, or add a test class (it lands in a CI shard) | [CI and releases](docs/contributing/ci-and-releases.md) |
| Cut, publish, or recover a release | [The release skill](.agents/skills/release/SKILL.md) |
| Open or rewrite a pull request description | [Pull requests](docs/contributing/pull-requests.md) |

## Documentation

`docs/llms/` is the consumer contract. Its reader is a coding agent, or a person, in a repository that uses the packages. That reader has the installed package and its own project files, but none of this repository's source, tests, or history. Keep contributor rules in this file and `docs/contributing/`.

| Surface | Owns |
| --- | --- |
| `docs/llms/index.md` | Task routing, and the rules that hold for every task |
| `docs/llms/<topic>.md` | Behavior, defaults, and the way to change them, with agent rules and a Verify step |
| `src/*/README.md` | What one package adds, one example, and links to the pages |
| `README.md` | Evaluation, the quick start, and the Support contract |

- **Each fact lives on one surface.** The others link to it. A property's row in `docs/llms/properties.md` is its only definition.
- **Keep one agent guide for the family.** The block that applications copy, and the index that it opens, live in headless-framework (`README.md` and `docs/llms/index.md`). Link to them; do not add a second block here. When you add, rename, or remove a package or a page, update that index too.
- **Keep the anchors that shipped packages link to:** `consumption-modes.md#hsdk001`, and the `<a id>` anchors in `README.md`.
- **Build every example you change** as a consumer project, in a local build and with `CI=true`.

## Pull requests

- **One PR per logical change against `main`.** Version pin bumps, the regenerated root `.editorconfig`, and renames land first in their own PR, so the behavior change reads on its own. Stack PRs only when asked.
- **This repository is public.** A title, description, commit message, or comment never names a private repository, a client or consumer app, or a local path. Write "a consumer app" and state the fact: which project type, consumption mode, and property misbehaved.
- **Summarize proof in one sentence,** by behavior. Before writing the description, read [Pull requests](docs/contributing/pull-requests.md).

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

- **`make test-static`** runs the repository-only test classes (analyzer rule coverage, version pins, test discipline) in seconds. Run it after any edit to a config file or a version pin.
- **`make verify`** runs the CI sequence: restore, `--no-incremental` build, pack, then the full suite, which takes minutes. It writes `artifacts/proof/<run>/summary.md`. State its result in the PR's Test section by behavior; never paste it.
- **`make test-class CLASS='*Name*'`** reruns matching tests against the packages from the last `make verify`. Those packages go stale when anything under `src/` changes, so rerun `make verify` first.
- **`make test-failed`** reruns, through `make test-class`, only the classes that failed in the last `make verify`, against its packages; it refuses when `src/` changed since that pack.
- **`make verify-affected`** is the gate to run once, on the final head, before you publish. It runs `make check`: `format-check`, `test-static`, then `verify`. The repo has one solution and one test project, so there is no narrower affected scope.
- **`make prove TEST='*method*' [BASE=origin/main]`** is a fix's regression proof: it runs the tests TEST selects on the merge base, with this checkout's changed test files copied in, then here, and passes only when they fail there and pass here. The PR's Test section names that test by the behavior it holds and says it fails on the base. Read the base log's tail: a base too old for the installed SDK (`global.json` disables roll-forward) also fails, for a reason that is not the bug.
- **`make build`** is incremental and asserts restore instead of restoring (run `make restore` after a package change). `make rebuild` is CI's `--no-incremental` build.
- **`HEADLESS_CONSUMER_SDK_VERSION=<version>`** picks the SDK that every throwaway consumer project builds with. The repository pins SDK 11 in `global.json` and builds and packs with it, but the consumer suite also has to pass on SDK 10, so CI runs each shard once unset (the pinned SDK) and once with `10.0.100`. Set it for any `make test-class` or `make verify` run: the fixture writes a `global.json` into each consumer with that version and `rollForward: latestFeature`, so the matching SDK must be installed. Tests that need a newer SDK than the one selected, such as the `net11.0` consumers, skip themselves with `Assert.SkipUnless`. A test that writes its own consumer `global.json` splices in `TestRepository.ConsumerSdkPinJson`; one that copies the repository's takes `TestRepository.ConsumerSdkVersion`, so neither hardcodes a version.

## Rules the code does not state

- **Local packs need a unique version.** The integration fixture refuses a package version that already exists in `~/.nuget/packages`, because the cached copy would shadow the packages under test. The Makefile packs as `0.0.0-local.<unix-time>`. When you pack by hand, pass `-p:MinVerVersionOverride=<x.y.z>-local.<n>`.
- **The build fails on unformatted C#.** `CSharpier.MSBuild` reports `Was not formatted` as a build error and does not fix the file. Run `dotnet tool restore`, then `dotnet csharpier format <path>`. After `make hooks`, the pre-commit hook formats staged C# files and the pre-push hook checks the C# files changed against upstream; neither builds. Keep the CSharpier version in `dotnet-tools.json` equal to the `CSharpier.MSBuild` version in `Directory.Packages.props`.
- **The SDK's own projects use plain `Microsoft.NET.Sdk`.** `Headless.NET.Sdk` policy targets are product behavior covered by the integration tests and do not apply to this repository's own projects.
- **Severities live only in the injected configs.** Edit `Headless.NET.Sdk.Analyzers.editorconfig` or `Headless.NET.Sdk.Tests.editorconfig`; each keeps one section per analyzer family with rules sorted by ID. The compiler and ReSharper's `jb inspectcode` both read them. `configurations/editorconfig.txt` is an editor-only scaffold, because a consumer `.editorconfig` outranks the SDK and a copied severity would pin that repository to the SDK version it was copied from. `editorconfig_scaffold_should_not_carry_analyzer_settings` fails if one is added. This repository's own root `.editorconfig` is generated from those files by `python3 eng/tools/sync_root_editorconfig.py`, because its projects use plain `Microsoft.NET.Sdk`; rerun the script after editing a shipped config, or `root_editorconfig_should_match_the_injected_configs` fails.
- **Version pins move together.** A tool or analyzer version appears in `Directory.Packages.props`, in the shipped props that expose it, and in `tests/Headless.NET.Sdk.TestToolVersions.Anchor`. The anchor exists only so that Dependabot opens bump PRs. `VersionConsistencyTests` fails when the three disagree.
- **Test names** use `should_{action}_{expected}_when_{condition}`.
- **Tests never wait on time.** `tests/BannedSymbols.Tests.txt` bans sleeps, `Task.Delay`, `Stopwatch`, and clock reads in test code (RS0030, an error); banned APIs inside a consumer-source string are not test code and are unaffected. A line that truly depends on real time suppresses RS0030 with the reason on the pragma: `#pragma warning disable RS0030 // wall-clock: <why>` or `// real-wait: <why>`. `TestDisciplineTests` (in `make test-static`) fails on a suppression without one, on an unconditional skip that names no issue (`#123` or a URL), and on a `Timeout` on `[Fact]` or `[Theory]`. A platform skip uses `Assert.SkipUnless(<capability>, <why>)`.

## Documentation

`docs/llms/` is the consumer contract. Its reader is a coding agent, or a person, in a repository that uses the packages. That reader has the installed package and its own project files, but none of this repository's source, tests, or history. Keep contributor rules in this file.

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

## CI and releases

- `main` requires the `final-status` job in `ci.yml`, so CI runs on every pull request and `final-status` always reports. Never add a workflow-level `paths` filter to `ci.yml`: a skipped workflow never reports the required check, and the pull request waits on it forever. The `changes` job decides instead: on a pull request that touches only files it lists as non-code (agent notes, the `Makefile`, hooks, editor settings, the PR template, Dependabot config), `validate` skips and `final-status` passes. Every other path counts as a code input, so add a new file to that list only when nothing CI builds, packs, or tests reads it. Pushes to `main` and dispatches always validate.
- CI and Publish both call `validate.yml`, which packs once and then runs the Linux test shards and the platform smoke jobs in parallel. The macOS smoke job runs only in Publish. Put a new validation job in `validate.yml`; add any other new CI job to the `needs` of `final-status`, and make `final-status` fail when that job fails or is cancelled.
- The Linux suite runs in six shards on `ubuntu-24.04-arm`: five name their test classes and the sixth excludes those names, so a new class lands in the sixth. Tests run in parallel within a class too (`xunit.runner.json`, `parallelMode: all`), so a shard is bound by its runner's cores: balance shards by the summed test time of their classes on the .NET 10 consumer SDK, and when you add a class to a named shard, also exclude it from the last one. A class groups tests by topic, and a test that must not overlap another sets `DisableParallelization`.
- Consumer builds in the suite share one NuGet HTTP cache (`Headless.NET.Sdk.Tests/nuget-http-cache` under the temp folder, kept across runs) and restore into their own packages folders. Delete that folder to make the next run fetch from nuget.org cold.
- Release tags have no `v` prefix: `0.4.3`, not `v0.4.3`. MinVer ignores prefixed tags.
- Pushing a tag publishes to GitHub Packages (`publish.yml`). The NuGet.org job runs only for a published GitHub Release and waits for environment approval. It does not rebuild: it publishes the packages from that tag's successful push run. Publishing is external and irreversible: push a tag or create a release only when explicitly asked.
- A version is published once. If a release goes out partly, inspect both registries and ship the next version.

## Pull requests

- **Write the PR description for the reviewer, in the shape the change needs:** there is no template to fill. Open with one or two sentences on what is different now and what was wrong before. Then add only what the diff cannot show: the problem as whoever hit it saw it; what now behaves differently and why it works; a contract change as its consumer sees it, and who it breaks; what a revert cannot undo; the questions you want answered, each linked to its hunk; and what shows it works on the head commit, by behavior, including what was not verified, summarized in a sentence from any gate summary or test report and never its table, output, or path; name a command only when it is the focused test command a reviewer can rerun (a test file or filter), never a gate or wrapper; for a fix, name the test that fails without it. Keep prose outside tables and code under about 300 words (450 for a large PR). Name headings for their content, and put screenshots, or a short clip for motion or timing, beside the claim they prove. A small change can be its summary and one line of proof.
- **Split by kind of change.** Version pin bumps, the regenerated root `.editorconfig`, and renames go in their own PR, stacked under the behavior change, so the behavior change reads on its own.
- **This repository is public.** A title, description, commit message, or comment never names a private repository, a client or consumer app, or a local path. Write "a consumer app" and state the fact: which project type, consumption mode, and property misbehaved.

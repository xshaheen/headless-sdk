# Headless .NET SDK: agent guide

Route a build task in a project that uses `Headless.NET.Sdk*` to the page that owns it. The pages describe what the packages do to your build, how to change it, and how to check the result.

This index covers the build SDK only. The [Headless agent guide](https://raw.githubusercontent.com/xshaheen/headless-framework/main/docs/llms/index.md) routes tasks across the whole Headless family.

## How to use these docs

1. Find the installed version. It is in the `Sdk` attribute, an `<Sdk>` element, a `PackageReference`, a `#:sdk` line, or the `msbuild-sdks` block of `global.json`.
2. Find the task in the [task router](#task-router) and read the linked page's agent rules before you edit a project file.
3. Finish with the page's **Verify** step. A passing incremental build is not proof, because it does not repeat the warnings of projects that it skips.
4. Check the pages against the installed version. They describe `main`, which can be ahead of your version. Replace `main` in the URL with the version's Git tag, which has no `v` prefix. Version 0.12.1 and earlier have no `docs/llms/` folder; read the `README.md` at their tag.

## Rules for every task

- Use one package per project. Each package contains the whole baseline. [Choose a package](../../README.md#choose-a-package) lists which one fits the project type.
- Set `TargetFramework` or `TargetFrameworks` in every project. The SDK supplies no default, except in file-based apps.
- Fix a warning at its cause. CI and `Release` builds turn compiler and analyzer warnings into errors by default; do not set `HeadlessTreatWarningsAsErrors=false` to get a green build.
- When RS0030 reports a banned API, use the replacement that its message names. Turn off a list only when the project has decided to allow those APIs.
- Do not add a `PackageVersion` or `PackageReference` for an analyzer or test extension that the SDK supplies.
- Change behavior only through the properties in [Properties](properties.md). A property that is not listed there is internal.
- Do not add the packages to a project whose owner has not chosen them. They have [no license](../../README.md#license-status).

## Task router

| Task | Read |
| --- | --- |
| Add the SDK to a project, share one version across a repository, combine it with another SDK, write a file-based app, or fix HSDK001 | [Consumption modes](consumption-modes.md) |
| Look up a property, its default, and its effect | [Properties](properties.md) |
| Change a rule severity, allow a banned API, fix NU1009 for an analyzer, or speed up local builds | [Analyzers and banned APIs](analyzers.md) |
| Explain a build that passes in Debug and fails in Release or CI, change the NuGet audit gate, use lock files, or stamp a local build with its commit | [CI, Release, and restore](ci-and-restore.md) |
| Create a test project or a shared test library, collect coverage, tune a test process that starts several hosts, or fix a test run that VSTest rejects | [Testing](testing.md) |
| Set package metadata, symbols, an SBOM, or exact sibling versions; fix HSDK002; publish a container; change `RollForward` | [Packaging and runtime defaults](packaging.md) |
| Write starter configuration files, or change `InternalsVisibleTo` and assembly attributes | [Scaffolding and assembly metadata](scaffolding.md) |

# Build and publish this repository

This page explains how to build, test, and publish the SDK packages. The repository has [no license](README.md#license-status).

## Set up

The repository needs the .NET SDK version in `global.json` and `make`. These commands install the tools, restore the packages, and report anything that is missing:

```bash
make bootstrap
make doctor
```

## Build and test

| Command | Use it to |
| --- | --- |
| `make build` | Build after an edit. |
| `make test-static` | Check analyzer rules, version pins, and test conventions in seconds. |
| `make verify` | Build, pack, and run the full test suite, as CI does. |
| `make test-class CLASS='*Name*'` | Rerun matching tests against the packages from the last `make verify`. |
| `make verify-affected` | Run every local check before a pull request. |

`make help` lists the other targets. `make verify` writes a summary under `artifacts/proof/`.

Without `make`, these commands do the same work as `make verify`:

```bash
version="0.0.0-local.$(date +%s)"
dotnet restore headless-sdk.slnx
dotnet build headless-sdk.slnx --configuration Release --no-restore -p:GeneratePackageOnBuild=false -p:MinVerVersionOverride="$version"
dotnet pack headless-sdk.slnx --configuration Release --no-restore --no-build -p:MinVerVersionOverride="$version" --output "./artifacts/packages-$version"
HEADLESS_PACKAGES_DIR="$PWD/artifacts/packages-$version" \
  dotnet test headless-sdk.slnx --configuration Release --no-restore --no-build
```

Each pack needs a new version. The tests refuse a version that is already in the NuGet cache, because the cached copy would hide the packages under test.

## Repository layout

| Path | Contents |
| --- | --- |
| `src/Headless.NET.Sdk/` | The base package and the build files that all six packages share |
| `src/Headless.NET.Sdk.*/` | The wrapper for each project type |
| `src/_shared/` | Packaging and metadata for the wrappers |
| `tests/Headless.NET.Sdk.Tests.Integrations/` | Tests that pack the SDKs and build sample projects with them |
| `docs/llms/` | Reference pages, for people and for coding agents |

A pull request that changes behavior also changes the matching page in `docs/llms/` and the README of each affected package.

## Publish

A release tag has no `v` prefix, for example `0.4.3`.

1. Push the tag. The publish workflow validates on Linux, Windows, and macOS, checks the package hashes, and publishes to GitHub Packages.
2. Publish a GitHub Release for the tag. The workflow waits for the run from step 1, checks its packages against the tag, and waits for approval in the `NuGet Release` environment. It then publishes those same packages to NuGet.org.

Neither feed can publish all six packages as one unit. If a release stops partway, fix the cause and publish a new version. Do not retry the same version.

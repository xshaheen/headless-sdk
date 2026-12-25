# Packaging and runtime defaults

## Agent rules

- Set `Authors` and `Company` yourself. The SDK does not supply them.
- Set `PackAsTool=false` on an `OutputType=Exe` project that you want to pack as an ordinary package.
- Set `StampVersion=true` on the build when you pack with `--no-build`. Otherwise, the assemblies report version `1.0.0`. See [Commit stamp in local builds](ci-and-restore.md#commit-stamp-in-local-builds).

## Package metadata

For projects that are not test projects, the SDK adds repository metadata to the package. It also packs these files when it finds them:

- A `README.md` in the project directory
- A `logo.png` in the project or solution directory
- A `LICENSE` or `LICENSE.txt` file
- A `THIRD-PARTY-NOTICES` file (`.txt` or `.md`) in the project directory

The SDK never sets `Authors` or `Company`. It generates `Copyright` from `Company`, then from `Authors`, then from the assembly name. The text has no build year, because a year from the clock would make one commit build different binaries in different years. `CopyrightYearStart` adds a fixed year. For a range, set `Copyright` yourself. The [property reference](properties.md#packages) lists the switches for each file.

## Symbols

`HeadlessSymbolFormat` selects how a package ships its debug symbols:

| Value | Result |
| --- | --- |
| `embedded` | The symbols are inside the assembly, and there is no symbol package. This is the default. |
| `snupkg` | Portable symbols go in a separate `.snupkg` file. |
| `none` | The package has no symbols. This is the default for Blazor WebAssembly, so that debug data does not reach the browser. |

A project's own `IncludeSymbols` and `SymbolPackageFormat` values override this property. `DebugType=portable` does not, because the .NET SDK sets the same value by default and Headless cannot tell the two apart. `HeadlessSymbolFormat=snupkg` keeps portable symbols.

The `embedded` and `snupkg` formats also set `EmbedUntrackedSources=true`. The symbols then contain generated source files, which SourceLink cannot fetch.

## Software bill of materials

This property adds an SPDX software bill of materials (SBOM) to the package:

```xml
<PropertyGroup>
  <GenerateSBOM>true</GenerateSBOM>
</PropertyGroup>
```

The SDK depends on `Microsoft.Sbom.Targets` and sets its version, so the project needs no reference to it.

## Sibling package versions

NuGet packs a `ProjectReference` as a dependency on version `x.y.z` or later. A consumer can therefore get one of your packages with a newer version of another. If the packages use each other's internals, that mix restores without an error and fails at run time with `MissingMethodException` or `TypeLoadException`.

This property packs each `ProjectReference` as the exact version `[x.y.z]`, so NuGet rejects a mixed set during restore:

```xml
<PropertyGroup>
  <HeadlessPinProjectReferenceVersions>true</HeadlessPinProjectReferenceVersions>
</PropertyGroup>
```

It belongs in the project that is packed or in `Directory.Build.props`. It has no effect on a project that packs its own `NuspecFile`.

NuGet has no supported setting for this, so the SDK relies on an internal NuGet target. If a later .NET SDK stops running that target, the pack fails with HSDK002 and does not produce a package with open version ranges.

## .NET tools

A project with `OutputType=Exe` is packed as a .NET tool by default (`PackAsTool=true`). Test projects, Web projects, and Aspire hosts are the exceptions. A `WinExe` project is not packed as a tool. Tool packages turn off `EnablePackageValidation`, because Microsoft's validation does not support them.

## Container images

On GitHub Actions, a Web project gets defaults for the .NET SDK's container publishing:

| Setting | Default |
| --- | --- |
| Registry | `ghcr.io` |
| Repository | `<owner>/<repository>/<assembly>` in kebab case, so each project has its own image |
| Tags on `main` | The project's `Version` and `latest`. A project without a version uses `1.0.<run number>` instead. |
| Tags on other branches | `0.0.1-preview.<commit>` |

`DisableSupportWebContainer=true` removes all of these defaults. The [property reference](properties.md#containers) lists the individual settings.

## Runtime defaults

**Newer runtimes.** Executables that are neither test nor Web projects set `RollForward=Major`, so they run on the next newer major version of .NET when theirs is missing. When theirs is installed, they run on it. `RollForward=LatestMajor` always picks the newest installed version. Web projects keep the .NET default. A server without the right runtime fails to start and does not serve traffic on an untested version.

**Strict JSON.** `HeadlessEnableStrictSystemTextJsonRuntimeDefaults=true` makes `System.Text.Json` respect required constructor parameters and nullable annotations, on `net9.0` and later. It is off by default because the switches affect the whole process and can break third-party serializers.

**`System.Runtime.Experimental`.** When a project references this package, the SDK removes the conflicting `System.Runtime.dll` reference that comes with .NET. This correction is always on.

## Verify

Pack the project and list the contents of the package:

```bash
dotnet pack --output artifacts
unzip -l 'artifacts/*.nupkg'
```

The list shows the README, the icon, the notices, and the SBOM that the package contains.

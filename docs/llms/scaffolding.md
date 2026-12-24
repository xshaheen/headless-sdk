# Scaffolding and assembly metadata

## Agent rules

- Run the scaffold target only when the repository lacks these files. Do not set `HeadlessOverwriteConfigFiles=true` without permission, because it replaces the repository's own files.
- Name test projects by the convention below to get access to internals. Do not add a second `InternalsVisibleTo` entry for a name that the SDK already covers.

## Configuration files

The SDK can write starter `.editorconfig`, `.csharpierignore`, `.gitignore`, and `.gitattributes` files. It does so only when this target runs:

```bash
dotnet build -t:HeadlessScaffoldConfigFiles
```

The files go to the solution directory, or to the project directory when there is no solution. Existing files are kept. These properties change what the target writes:

| Property | Default | Effect |
| --- | --- | --- |
| `HeadlessConfigFilesDir` | Solution or project directory | Sets the destination. |
| `HeadlessCopyEditorConfigToSolutionDir` | `false` | `true` writes `.editorconfig`. |
| `HeadlessCopyCSharpierIgnoreToSolutionDir` | `HeadlessCopyDefaultConfigFilesToSolutionDir` | `true` writes `.csharpierignore`. |
| `HeadlessCopyGitIgnoreToSolutionDir` | `HeadlessCopyDefaultConfigFilesToSolutionDir` | `true` writes `.gitignore`. |
| `HeadlessCopyGitAttributesToSolutionDir` | `HeadlessCopyDefaultConfigFilesToSolutionDir` | `true` writes `.gitattributes`. |
| `HeadlessCopyDefaultConfigFilesToSolutionDir` | `false` | `true` writes all four. |
| `HeadlessOverwriteConfigFiles` | `false` | `true` replaces existing files. |

When no `HeadlessCopy*` property is `true`, the target writes all four files.

The `.editorconfig` file contains editor, formatter, and ReSharper settings only. Rule severities stay in the package, so an SDK upgrade can change them. A severity in your own `.editorconfig` overrides the package. Severities copied from an older scaffold therefore keep the old values until you delete them.

## `InternalsVisibleTo`

An unsigned project that is not a test project exposes its internals to four assemblies:

- `<project>.Tests.Architecture`
- `<project>.Tests.Unit`
- `<project>.Tests.Integration`
- `<project>.Tests.Acceptance`

`HeadlessEmitInternalsVisibleToAttributes=false` removes them.

## Assembly attributes

Each assembly records the Headless SDK name and project type as `AssemblyMetadata`. It is also marked `CLSCompliant(false)`, unless `HeadlessEmitClsCompliantAttribute=false`.

## Verify

After you scaffold, `git status --short` lists the files that the target wrote. To check the friend assemblies of a project, print the items that the build uses:

```bash
dotnet msbuild App.csproj -getItem:InternalsVisibleTo
```

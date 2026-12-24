# Consumption modes

A project can use a Headless SDK in five ways. The build, pack, and analyzer policy is the same in all of them. Examples use `x.y.z` for the package version and `Headless.NET.Sdk` for the package; every other family member works the same way unless a section says otherwise.

## Agent rules

- Keep the mode that the repository already uses. For a new project, prefer the project SDK, and take the version from `global.json` when several projects share it.
- Do not combine modes in one project, such as a Headless project SDK and a `PackageReference` to a Headless SDK.
- In PackageReference mode, add the [restore bootstrap](#restore-bootstrap) in the same change as the reference.

## Project SDK

The project names the Headless SDK and its version:

```xml
<Project Sdk="Headless.NET.Sdk/x.y.z">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
</Project>
```

The version may be left out only when `global.json` supplies it.

## `global.json` SDK

`global.json` sets the version once for the repository. List only the packages that you use:

```json
{
  "sdk": {
    "version": "10.0.100",
    "rollForward": "latestFeature"
  },
  "msbuild-sdks": {
    "Headless.NET.Sdk": "x.y.z",
    "Headless.NET.Sdk.Web": "x.y.z",
    "Headless.NET.Sdk.Test": "x.y.z",
    "Headless.NET.Sdk.Razor": "x.y.z",
    "Headless.NET.Sdk.BlazorWebAssembly": "x.y.z",
    "Headless.NET.Sdk.WindowsDesktop": "x.y.z"
  }
}
```

`rollForward: latestFeature` accepts any installed .NET 10 SDK. Projects then omit the version:

```xml
<Project Sdk="Headless.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
</Project>
```

## Additional SDK

An `<Sdk>` element adds Headless to a project that already has an SDK:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <Sdk Name="Headless.NET.Sdk" Version="x.y.z" />

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
</Project>
```

The first SDK does not have to come from Microsoft.

### Aspire AppHost

An AppHost on Aspire 17 no longer needs `Aspire.AppHost.Sdk`, so it can use Headless as its [project SDK](#project-sdk):

```xml
<Project Sdk="Headless.NET.Sdk/x.y.z">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Aspire.Hosting.AppHost" Version="17.0.2" />
  </ItemGroup>
</Project>
```

A project that still names `Aspire.AppHost.Sdk/17.0.2` reports ASPIRE012, which fails CI and AI-agent builds. See [Aspire's migration guidance](https://aka.ms/aspire/diagnostics/aspire012).

## PackageReference

NuGet does not load a package's build files during restore, so a referenced package cannot set restore policy. This mode therefore needs two pieces: the restore bootstrap and the package reference.

### Restore bootstrap

These settings go in `Directory.Build.props`:

```xml
<Project>
  <PropertyGroup>
    <NuGetAudit>true</NuGetAudit>
    <NuGetAuditMode>all</NuGetAuditMode>
    <NuGetAuditLevel>low</NuGetAuditLevel>
    <RestoreLockedMode
      Condition="Exists('$(MSBuildProjectDirectory)/packages.lock.json')"
    >true</RestoreLockedMode>
    <WarningsNotAsErrors>$(WarningsNotAsErrors);NU1900;NU1901;NU1902;NU1903;NU1904;NU1905</WarningsNotAsErrors>
  </PropertyGroup>
</Project>
```

### Package reference

The project keeps its Microsoft SDK and references the package:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Headless.NET.Sdk" Version="x.y.z" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

Each package pairs with one Microsoft SDK:

| Package | `Sdk` attribute |
| --- | --- |
| `Headless.NET.Sdk` | `Microsoft.NET.Sdk` |
| `Headless.NET.Sdk.Web` | `Microsoft.NET.Sdk.Web` |
| `Headless.NET.Sdk.Test` | `Microsoft.NET.Sdk`, with `<OutputType>Exe</OutputType>` in the project |
| `Headless.NET.Sdk.Razor` | `Microsoft.NET.Sdk.Razor` |
| `Headless.NET.Sdk.BlazorWebAssembly` | `Microsoft.NET.Sdk.BlazorWebAssembly` |
| `Headless.NET.Sdk.WindowsDesktop` | `Microsoft.NET.Sdk`, with `UseWPF` or `UseWindowsForms` in the project |

### HSDK001

Warning HSDK001 means that the restore settings are weaker than the bootstrap. The message names the missing settings. Like other warnings, it fails CI and AI-agent builds.

- An unset audit property takes NuGet's default. A project that targets `net10.0` or later needs no audit settings; an earlier target needs `NuGetAuditMode=all`.
- On CI, a project with a lock file also needs `RestoreLockedMode=true`. The check reads that value from `Directory.Build.props` or the command line, not from the project file.

## File-based app

A `#:sdk` directive selects the package. The .NET SDK supplies the target framework.

```csharp
#:sdk Headless.NET.Sdk@x.y.z

Console.WriteLine("Hello from Headless");
```

```bash
dotnet run App.cs
```

File-based apps always use a relaxed analyzer profile, because one source file cannot follow rules written for a project. No property turns the profile off.

All six packages accept `#:sdk`. In a file-based app, `Headless.NET.Sdk.BlazorWebAssembly` and `Headless.NET.Sdk.WindowsDesktop` build on `Microsoft.NET.Sdk`, because one source file cannot contain Blazor, WPF, or Windows Forms items.

## GitHub Packages feed

Stable versions are on NuGet.org and need no extra feed. Builds that exist only on GitHub Packages need this `nuget.config` and an account or token that can read packages:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="github" value="https://nuget.pkg.github.com/xshaheen/index.json" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="github">
      <package pattern="Headless.NET.Sdk*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
  <auditSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
  </auditSources>
</configuration>
```

The mapping takes the Headless family from GitHub Packages and everything else from NuGet.org. Credentials belong in a NuGet credential provider or the CI secret store, never in this file.

## Verify

This command prints the package that the project uses. It prints an empty line when no Headless SDK is active. In PackageReference mode, restore the project first.

```bash
dotnet msbuild App.csproj -getProperty:HeadlessSdkName
```

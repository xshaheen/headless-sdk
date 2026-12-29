# Headless.NET.Sdk

`Headless.NET.Sdk` is an MSBuild SDK for .NET libraries and console apps. It builds on `Microsoft.NET.Sdk` and adds analyzers, banned-API lists, NuGet audit, warnings as errors on CI, and packaging defaults. It works in any compatible .NET project.

## Use

Use the package version for `x.y.z`.

```xml
<Project Sdk="Headless.NET.Sdk/x.y.z">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
</Project>
```

A project that cannot change its SDK can reference the package:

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

A PackageReference also needs the [restore bootstrap](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/consumption-modes.md#restore-bootstrap). Without it, the build can report warning HSDK001.

## What it adds

- Compiler warnings (including active nullable warnings) and analyzer warnings are errors on CI and in Release builds (`HeadlessTreatWarningsAsErrors` opts out or opts in).
- Six analyzer packages and every .NET analyzer category run in each build.
- Three banned-API lists cover error-prone .NET APIs, Newtonsoft.Json, and .NET guard helpers such as `ArgumentNullException.ThrowIfNull`. Each list can be turned off.
- NuGet audit checks direct and transitive dependencies. Its findings are warnings by default.
- Console executables are packed as .NET tools. Executables other than web apps run on a newer major runtime when theirs is missing.
- Packages embed their debug symbols.
- `Copyright` defaults to `Copyright © <Company>`, without a build year.
- Local builds leave the commit out of the assembly, so a new commit does not recompile every project.

The package affects only the project that references it. Every project must set its target framework.

The other packages in the family cover [Web](https://www.nuget.org/packages/Headless.NET.Sdk.Web), [Test](https://www.nuget.org/packages/Headless.NET.Sdk.Test), [Razor](https://www.nuget.org/packages/Headless.NET.Sdk.Razor), [Blazor WebAssembly](https://www.nuget.org/packages/Headless.NET.Sdk.BlazorWebAssembly), and [Windows desktop](https://www.nuget.org/packages/Headless.NET.Sdk.WindowsDesktop) projects.

## More information

- [Consumption modes](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/consumption-modes.md), including `global.json`, additional SDK, PackageReference, and file-based apps
- [Properties](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/properties.md)
- [Analyzers and banned APIs](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/analyzers.md)
- [CI, Release, and restore](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/ci-and-restore.md)
- [Packaging and runtime defaults](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/packaging.md)

## License

This package has no license. The source is public to read, but no one is granted the right to use, modify, or redistribute it.

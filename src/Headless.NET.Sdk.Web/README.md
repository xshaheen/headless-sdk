# Headless.NET.Sdk.Web

`Headless.NET.Sdk.Web` is an MSBuild SDK for ASP.NET Core apps and APIs. It builds on `Microsoft.NET.Sdk.Web`. It has the complete Headless baseline: analyzers, banned APIs, NuGet audit, warnings as errors on CI, and packaging defaults. It does not need the `Headless.NET.Sdk` package. It works in any compatible .NET project.

## Use

Use the package version for `x.y.z`.

```xml
<Project Sdk="Headless.NET.Sdk.Web/x.y.z">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
</Project>
```

A project that cannot change its SDK can reference the package:

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Headless.NET.Sdk.Web" Version="x.y.z" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

A PackageReference also needs the [restore bootstrap](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/consumption-modes.md#restore-bootstrap).

## Web defaults

- `IsPackable` is `false`.
- `RollForward` keeps the .NET default, so a server does not start on an untested major runtime.
- On GitHub Actions, the project gets container settings for `ghcr.io`, with one image for each project. See [Container images](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/packaging.md#container-images). `DisableSupportWebContainer=true` removes them.

## More information

- [Consumption modes](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/consumption-modes.md), including `global.json`, additional SDK, PackageReference, and file-based apps
- [Properties](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/properties.md)
- [Analyzers and banned APIs](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/analyzers.md)
- [CI, restore, and AI-agent builds](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/ci-and-restore.md)

## License

This package has no license. The source is public to read, but no one is granted the right to use, modify, or redistribute it.

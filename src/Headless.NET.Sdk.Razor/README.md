# Headless.NET.Sdk.Razor

`Headless.NET.Sdk.Razor` is an MSBuild SDK for Razor class libraries. It builds on `Microsoft.NET.Sdk.Razor`. It has the complete Headless baseline: analyzers, banned APIs, NuGet audit, warnings as errors on CI, and packaging defaults. It does not need the `Headless.NET.Sdk` package. It works in any compatible .NET project.

## Use

Use the package version for `x.y.z`.

```xml
<Project Sdk="Headless.NET.Sdk.Razor/x.y.z">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
</Project>
```

With a PackageReference, the project uses `Microsoft.NET.Sdk.Razor` and also needs the [restore bootstrap](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/consumption-modes.md#restore-bootstrap).

## Razor defaults

`IsPackable` is `true`.

## More information

- [Consumption modes](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/consumption-modes.md), including `global.json`, additional SDK, PackageReference, and file-based apps
- [Properties](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/properties.md)
- [Analyzers and banned APIs](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/analyzers.md)
- [CI, restore, and AI-agent builds](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/ci-and-restore.md)
- [Packaging and runtime defaults](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/packaging.md)

## License

This package has no license. The source is public to read, but no one is granted the right to use, modify, or redistribute it.

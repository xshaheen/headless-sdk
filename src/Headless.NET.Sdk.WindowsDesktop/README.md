# Headless.NET.Sdk.WindowsDesktop

`Headless.NET.Sdk.WindowsDesktop` is an MSBuild SDK for WPF and Windows Forms projects. It builds on `Microsoft.NET.Sdk.WindowsDesktop`. It has the complete Headless baseline: analyzers, banned APIs, NuGet audit, warnings as errors on CI, and packaging defaults. It does not need the `Headless.NET.Sdk` package. It works in any compatible .NET project.

## Use

Use the package version for `x.y.z`. A Windows Forms project sets `UseWindowsForms` in place of `UseWPF`.

```xml
<Project Sdk="Headless.NET.Sdk.WindowsDesktop/x.y.z">
  <PropertyGroup>
    <TargetFramework>net10.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
  </PropertyGroup>
</Project>
```

With a PackageReference, the project uses `Microsoft.NET.Sdk`, still sets `UseWPF` or `UseWindowsForms`, and also needs the [restore bootstrap](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/consumption-modes.md#restore-bootstrap). `Microsoft.NET.Sdk.WindowsDesktop` in the project's `Sdk` attribute reports NETSDK1137, which fails CI and AI-agent builds.

## Windows desktop defaults

- `IsPackable` is `true`.
- CA2007, which requires `ConfigureAwait`, is off. `HeadlessEnforceConfigureAwait=true` turns it on for a library.

## More information

- [Consumption modes](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/consumption-modes.md), including `global.json`, additional SDK, PackageReference, and file-based apps
- [Properties](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/properties.md)
- [Analyzers and banned APIs](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/analyzers.md)
- [CI, restore, and AI-agent builds](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/ci-and-restore.md)
- [Packaging and runtime defaults](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/packaging.md)

## License

This package has no license. The source is public to read, but no one is granted the right to use, modify, or redistribute it.

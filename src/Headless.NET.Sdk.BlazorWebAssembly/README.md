# Headless.NET.Sdk.BlazorWebAssembly

`Headless.NET.Sdk.BlazorWebAssembly` is an MSBuild SDK for Blazor WebAssembly apps. It builds on `Microsoft.NET.Sdk.BlazorWebAssembly`. It has the complete Headless baseline: analyzers, banned APIs, NuGet audit, warnings as errors on CI, and packaging defaults. It does not need the `Headless.NET.Sdk` package. It works in any compatible .NET project.

## Use

Use the package version for `x.y.z`.

```xml
<Project Sdk="Headless.NET.Sdk.BlazorWebAssembly/x.y.z">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.AspNetCore.Components.WebAssembly" Version="10.0.16" />
  </ItemGroup>
</Project>
```

The app must reference `Microsoft.AspNetCore.Components.WebAssembly`, as it does with Microsoft's SDK. Without it, the build fails with CS0234.

With a Headless PackageReference, the project uses `Microsoft.NET.Sdk.BlazorWebAssembly` and also needs the [restore bootstrap](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/consumption-modes.md#restore-bootstrap).

## Blazor WebAssembly defaults

- `IsPackable` is `false`.
- `HeadlessSymbolFormat` is `none`. Embedded symbols would make the browser download larger and expose debug data.

## More information

- [Consumption modes](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/consumption-modes.md), including `global.json`, additional SDK, PackageReference, and file-based apps
- [Properties](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/properties.md)
- [Analyzers and banned APIs](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/analyzers.md)
- [CI, restore, and AI-agent builds](https://github.com/xshaheen/headless-sdk/blob/main/docs/llms/ci-and-restore.md)

## License

This package has no license. The source is public to read, but no one is granted the right to use, modify, or redistribute it.

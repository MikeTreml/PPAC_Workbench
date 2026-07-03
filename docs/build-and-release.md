# Build and Release

How to build, test, and distribute the PPAC Workbench app. This is about the app
itself; the Power Platform operations pipelines are under [../pipelines](../pipelines).

## Prerequisites

- .NET 8 SDK
- Windows (the app is WPF / `net8.0-windows`)

## Build and test locally

```powershell
dotnet build PPACWorkbench.slnx -c Release
dotnet test  tests/PPACWorkbench.Core.Tests/PPACWorkbench.Core.Tests.csproj
```

## Run locally

```powershell
dotnet run --project src/PPACWorkbench.App
```

## Continuous integration

[../azure-pipelines.yml](../azure-pipelines.yml) runs on every PR to `main` and on
`main` itself:

- **BuildTest stage** (all triggers): restore, build Release, run the unit tests
  with TRX results published to the run.
- **Publish stage** (`main` only): produces a self-contained Windows build and
  publishes it as the `ppac-workbench-win-x64` artifact.

WPF requires a Windows agent, so both stages use `windows-latest`.

## Distribution: self-contained publish

Operators should not need to install the .NET runtime or PowerShell separately, so
the release is **self-contained** (runtime + all dependencies bundled).

```powershell
dotnet publish src/PPACWorkbench.App -p:PublishProfile=win-x64
# output: src/PPACWorkbench.App/bin/Publish/win-x64/
```

or explicitly:

```powershell
dotnet publish src/PPACWorkbench.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o out
```

Zip the output folder and hand it to operators; they run `PPACWorkbench.App.exe`.

### Why not single-file?

`PublishSingleFile` is intentionally **off**. The app depends on the PowerShell SDK
(`Microsoft.PowerShell.SDK`) for the governance cmdlet path, and that dependency
does not bundle cleanly into a single executable. The output is a folder instead.

### Size expectation

A self-contained build is large - roughly **180 MB across ~480 files** - because it
carries the full .NET runtime and the PowerShell SDK. That is expected. If you would
rather ship a small build and require operators to have the .NET 8 Desktop Runtime
installed, publish framework-dependent instead:

```powershell
dotnet publish src/PPACWorkbench.App -c Release -r win-x64 --self-contained false -o out
```

## Versioning

The app version defaults to `0.1.0` (in the App `.csproj`) and is overridden at
publish time with `-p:Version=<n>`. The CI Publish stage stamps it with the pipeline
`Build.BuildNumber`.

# PPAC Workbench Operator Guide

## Getting the app

Operators run a self-contained build (no separate .NET or PowerShell install needed).
See [build-and-release.md](build-and-release.md) for how it is built and published;
the CI produces a downloadable `ppac-workbench-win-x64` artifact on every `main` build.

## Prerequisites

- Windows machine with access to the tenant.
- Power Platform CLI installed by the Windows MSI.
- PAC updated with `pac install latest`.
- For unified packages, `C:\AOSService\PackagesLocalDirectory\bin\ModelUtil.exe` must exist on the machine running the conversion.
- For governance actions, install `Microsoft.PowerApps.Administration.PowerShell`.

## Safe App Install Or Update Flow

1. Open PPAC Workbench.
2. Go to Auth and run `Check PAC`.
3. Create or select a PAC auth profile.
4. Go to Environments and refresh the environment list.
5. Select the target environment.
6. Go to Apps.
7. Choose `NotInstalled`, `Installed`, or `All`.
8. Refresh the app list.
9. Select apps in the grid.
10. Click `Install / Update`.
11. Watch the live log and refresh Run History after completion.

Microsoft documents `pac application install` as the install and update command for Dataverse application packages. PPAC Workbench uses that path first.

## Unified Package Flow

1. Go to Unified Packages.
2. Select the AX deployable runtime ZIP.
3. Confirm the `ModelUtil.exe` path.
4. Confirm the unified output folder.
5. Confirm the target environment URL or ID.
6. Click `Convert and Deploy`.
7. Watch the live log for the `ModelUtil.exe` conversion and `pac package deploy` step.

## Governance Flow

1. Go to Governance.
2. Enter the environment name or ID. If blank, the selected environment ID is used.
3. Enter the desired protection level, such as `Basic`.
4. Click `Preview`.
5. Click `Apply` only after the preview is correct.

## Environment Ops

The Environment Ops page covers lifecycle and access for the header-selected environment: backup, list-backups, restore, copy, create, reset, delete, and user/group role assignment. Destructive operations (restore, copy, reset, delete) prompt for confirmation and can be cancelled mid-run; cancelling kills the underlying pac process.

## Solutions

The Solutions page lists solutions for the selected environment and supports export, import (with plug-in activation, force overwrite, publish, stage-and-upgrade), apply upgrade, get/set online version, delete, publish-all, Power Apps Checker, SolutionPackager pack/unpack, and add-solution-component.

## Data, Power Pages, Catalog

- Data: `pac data export/import` with a Configuration Migration Tool schema file.
- Power Pages: list websites, download/upload website content, and download/upload code sites.
- Catalog: list items, install to a target environment, submit approval requests, and poll request status by tracking id.

## Reports

The Reports screen exports a CSV with:

- Environment name
- Environment ID
- Environment URL
- App friendly name
- App unique name
- Publisher
- Version
- Install state

Use `Current environment only` for a fast export. Disable it when you need a tenant-wide app matrix.

## Pipelines

For the scheduled/repeatable counterpart to these operator flows, see the Azure
DevOps pipelines under [../pipelines](../pipelines) and the capability map in
[coverage-matrix.md](coverage-matrix.md).

## Local Data

PPAC Workbench writes non-secret settings and run history under:

```text
%LOCALAPPDATA%\PPACWorkbench
```

Do not store client secrets in settings. Use PAC auth profiles for normal operator workflows.

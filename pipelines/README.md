# PPAC Workbench Pipelines

Azure DevOps pipeline counterparts to the PPAC Workbench app. The app is for
ad-hoc, eyes-on operator work; these pipelines are the scheduled/repeatable
version of the same `pac` verbs, run through the
[Power Platform Build Tools](https://learn.microsoft.com/en-us/power-platform/alm/devops-build-tool-tasks).

## One-time setup

1. **Install the Power Platform Build Tools** extension into your Azure DevOps
   organization (Marketplace: *Power Platform Build Tools*). All tasks below use
   the v2 tasks.
2. **Create an app registration** (service principal) and give it Power Platform
   admin access:
   - `pac admin create-service-principal --environment <env>` for a per-environment
     application user, or grant tenant-wide admin consent in the Power Platform
     admin center.
   - Store the tenant id, client id, and client secret.
3. **Create a service connection** in ADO of type *Power Platform*, named to match
   `ppSpnServiceConnection` below (default `PP-Admin-ServiceConnection`). Use the
   app registration from step 2.
4. **Create variable groups** (Pipelines → Library) — see
   [variables/README.md](variables/README.md). At minimum a group per environment
   holding its URL and any group object ids.
5. **Create ADO Environments** with approval checks for anything that overwrites a
   target: `UAT-Refresh`, `PROD-Deploy`, `PROD-Restore`. These are the pipeline
   equivalent of the confirmation dialogs in the app.

## Conventions used by every pipeline

- `PowerPlatformToolInstaller@2` is always the first task in a job — it puts `pac`
  on the agent.
- Auth is always `authenticationType: PowerPlatformSPN` with a service connection;
  interactive PAC auth profiles are not used in pipelines.
- Agents are `windows-latest` **except** the unified-package convert, which needs a
  self-hosted agent with `C:\AOSService\PackagesLocalDirectory\bin\ModelUtil.exe`.
- Destructive operations (copy, restore, deploy, reset) run under a deployment job
  targeting an ADO Environment so an approval gate applies.
- Environment-specific values (URLs, group ids, app lists) live in variable groups,
  not in the YAML, so one file is reusable across DEV/UAT/PROD.

## Pipelines

| File | Trigger | What it does |
|------|---------|--------------|
| [backup-environment.yml](backup-environment.yml) | schedule + manual | Labeled manual backup of an environment. Standalone and reusable as a template. |
| [restore-environment.yml](restore-environment.yml) | manual + approval | Restores an environment from its latest or point-in-time backup (companion to backup). |
| [refresh-sandbox.yml](refresh-sandbox.yml) | manual + approval | Backs up the target, copies a source environment onto it, re-applies governance + team access. |
| [app-update-ring.yml](app-update-ring.yml) | schedule + manual | Installs/updates a pinned list of Dynamics 365 apps in sandbox, then prod after approval. |
| [deploy-unified-package.yml](deploy-unified-package.yml) | manual + approval | Converts an AX deployable ZIP with ModelUtil and deploys it (self-hosted agent). |
| [solution-ci.yml](solution-ci.yml) | CI on solution source | Builds a managed solution from source, runs Checker, publishes the zip as an artifact. |
| [solution-cd.yml](solution-cd.yml) | manual + approval | Imports the managed artifact to test, then prod (stage-and-upgrade, settings file). |
| [data-snapshot.yml](data-snapshot.yml) | schedule | Exports configuration/reference data to a dated, retained artifact for DR and drift tracking. |
| [tenant-app-report.yml](tenant-app-report.yml) | schedule | Exports a per-environment app matrix CSV as a build artifact. |
| [governance-enforce.yml](governance-enforce.yml) | schedule | Re-asserts governance + org settings from config across environments. |

## Coverage

See [docs/coverage-matrix.md](../docs/coverage-matrix.md) for the full map of each
Build Tools task to its Workbench page and (where one exists) its pipeline.

## Templates

- [templates/backup-step.yml](templates/backup-step.yml) — a reusable "labeled backup"
  step set included by the refresh and deploy pipelines so every risky operation is
  preceded by a restore point.

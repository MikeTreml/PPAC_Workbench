# Variable groups

Create these under **Pipelines → Library** in Azure DevOps. Names are referenced by
the pipeline YAML via `variables: - group: <name>`. Keep secrets (client secret) as
secret variables, or better, only on the service connection.

## How the environment is selected

Every Build Tools task authenticates through a **service connection**
(`PowerPlatformSPN`). Each task also accepts an optional `Environment` input
(default `$(BuildTools.EnvironmentUrl)`) that **overrides** the connection's
environment URL. These pipelines pass `Environment: $(environmentUrl)` explicitly,
so a **single** service connection can target DEV/UAT/PROD by varying the
`environmentUrl` variable per group — you do not need one service connection per
environment (though you can if you prefer stricter isolation).

## `pp-common`

Shared by every pipeline.

| Variable | Example | Notes |
|----------|---------|-------|
| `ppSpnServiceConnection` | `PP-Admin-ServiceConnection` | Name of the ADO Power Platform service connection. |

## `pp-env-dev`, `pp-env-uat`, `pp-env-prod`

One group per environment. Duplicate and change the values.

| Variable | Example | Notes |
|----------|---------|-------|
| `environmentUrl` | `https://yourorg.crm.dynamics.com` | Environment URL or ID. |
| `governanceProtectionLevel` | `Standard` | `Standard` (managed environment on) or `Basic` (off) - the only values the SetGovernanceConfig task accepts. |
| `testTeamObjectId` | `00000000-0000-0000-0000-000000000000` | Entra group object id for post-refresh access grants (non-prod). |
| `testTeamName` | `UAT Testers` | Display name for the Dataverse team. |

## `pp-spn`

Service-principal credentials, used only by [tenant-app-report.yml](../tenant-app-report.yml)
to authenticate raw `pac` calls that have no dedicated Build Tools task. Same SP as
`pac admin create-service-principal` produces.

| Variable | Example | Notes |
|----------|---------|-------|
| `ppTenantId` | `2b0463ed-...` | Entra tenant id. |
| `ppClientId` | `adde6d52-...` | App registration (client) id. |
| `ppClientSecret` | `***` | **Mark as secret.** Client secret. |

## `pp-solution`

Used by the solution CI/CD pair.

| Variable | Example | Notes |
|----------|---------|-------|
| `solutionName` | `MyUnmanagedSolution` | Unique name of the solution in Dataverse. |
| `devEnvironmentUrl` | `https://yourorg-dev.crm.dynamics.com` | Source of exports. |

## Config files (checked into the repo, not variable groups)

- `pipelines/config/app-list.json` — the pinned Dynamics 365 app list for the update
  ring. Format is the `PowerPlatformInstallApplication` application-list schema.
- `pipelines/config/deployment-settings.<env>.json` — connection references and
  environment variables applied on solution import (`--settings-file`). This is the
  "Set Connection Variables" concern that lives in pipelines rather than the app.

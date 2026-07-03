# PPAC Workbench API Surfaces

## Preferred Order

1. PAC CLI documented command.
2. Power Platform API documented endpoint.
3. PowerApps Administration PowerShell documented cmdlet.
4. Dataverse Web API for environment-local inspection.
5. PPAC deep link for documented UI-only workflows.

## Auth

- Check PAC version: `pac --version`
- Update PAC: `pac install latest`
- Create profile: `pac auth create`
- List profiles: `pac auth list`

## Environments

- Primary command: `pac admin list --json`
- Normalized fields: environment ID, display name, environment URL, type, region.

## App Install And Update

- List command: `pac application list --environment <environment-id> --installState <state> --output <file>`
- Install/update command: `pac application install --environment <environment-id> --application-name <unique-name>`
- Supported install states in the app: `All`, `Installed`, `NotInstalled`

Microsoft's current PAC application reference describes `install` as installing or updating a Dataverse application in a target environment.

## Power Platform API Fallback

The core library includes a Power Platform API client for application package list, install, and operation polling:

- `GET https://api.powerplatform.com/appmanagement/environments/{environmentId}/applicationPackages?api-version=2022-03-01-preview`
- `POST https://api.powerplatform.com/appmanagement/environments/{environmentId}/applicationPackages/{uniqueName}/install?api-version=2022-03-01-preview`
- `GET https://api.powerplatform.com/appmanagement/environments/{environmentId}/operations/{operationId}?api-version=2022-03-01-preview`

The current UI keeps PAC as the default operator path. Wire API fallback into a future action when a specific app package requires it.

## Environment Lifecycle And Access

- Backup: `pac admin backup --environment <env> --label <label>`
- List backups: `pac admin list-backups --environment <env>`
- Restore: `pac admin restore --source-env <env> --selected-backup <latest|datetime> [--target-env <env>]`
- Copy: `pac admin copy --source-env <env> --target-env <env> --type <MinimalCopy|FullCopy>`
- Create: `pac admin create --name <name> --type <type> [--region --currency --language --domain]`
- Reset: `pac admin reset --environment <env>`
- Delete: `pac admin delete --environment <env>`
- Assign user: `pac admin assign-user --environment <env> --user <upn|objectId> --role <role>`
- Assign group: `pac admin assign-group --environment <env> --group <objectId> --group-name <name> --role <role> --team-type <type> --membership-type <type>`

## Solutions

- List: `pac solution list --environment <env> [--includeSystemSolutions]`
- Export: `pac solution export --environment <env> --name <name> --path <zip> [--managed] [--overwrite]`
- Import: `pac solution import --environment <env> --path <zip> [--activate-plugins --force-overwrite --publish-changes --stage-and-upgrade --skip-lower-version]`
- Apply upgrade: `pac solution upgrade --environment <env> --solution-name <name>`
- Get/set version: `pac solution online-version --environment <env> --solution-name <name> [--solution-version <ver>]`
- Delete: `pac solution delete --environment <env> --solution-name <name>`
- Publish all: `pac solution publish --environment <env>`
- Checker: `pac solution check --environment <env> --path <zip> [--outputDirectory <dir>]`
- Pack/unpack: `pac solution pack|unpack --zipfile <zip> --folder <dir> --packagetype <Unmanaged|Managed|Both>`
- Add component: `pac solution add-solution-component --environment <env> --solutionUniqueName <name> --component <schemaName|id> --componentType <value>`

## Data

- Export: `pac data export --environment <env> --schemaFile <xml> [--dataFile <zip>] [--overwrite]`
- Import: `pac data import --environment <env> --data <zip|dir> [--connection-count <n>]`

## Power Pages

- List: `pac pages list --environment <env>`
- Download: `pac pages download --environment <env> --path <dir> --webSiteId <id> [--overwrite] [--modelVersion <Standard|Enhanced>]`
- Upload: `pac pages upload --environment <env> --path <dir> [--deploymentProfile <name>] [--forceUploadAll] [--modelVersion <ver>]`
- Download code site: `pac pages download-code-site --environment <env> --path <dir> --webSiteId <id> [--overwrite]`
- Upload code site: `pac pages upload-code-site --rootPath <dir> [--compiledPath <dir>] [--siteName <name>]`

## Catalog

- List: `pac catalog list --environment <env>`
- Install: `pac catalog install --environment <env> --catalog-item-id <id> [--target-env <env>] [--target-version <ver>] [--poll-status]`
- Submit: `pac catalog submit --environment <env> --path <doc> [--package-zip <zip>] [--solution-zip <zip>] [--poll-status]`
- Status: `pac catalog status --environment <env> --tracking-id <id> --type <Install|Submit>`

## Unified Package

- Convert: `ModelUtil.exe -convertToUnifiedPackage -file=<zip> -outputpath=<folder>`
- Deploy: `pac package deploy --logConsole --environment <environment> --package <TemplatePackage.dll>`

## Governance And Org Settings

- Cmdlet: `Set-AdminPowerAppEnvironmentGovernanceConfiguration` (set `protectionLevel`)
- List settings: `pac env list-settings --environment <env> [--filter <text>]`
- Update setting: `pac env update-settings --environment <env> --name <setting> --value <value>`

## Connection Validation

- Who am I: `pac env who` (Auth page button)

## Extensibility

Missing functions are represented by the action registry in:

```text
src\PPACWorkbench.Core\Actions
```

Each action declares:

- ID
- display name
- runner kind
- required inputs
- command/API template
- confirmation requirement

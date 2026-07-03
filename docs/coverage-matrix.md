# Coverage Matrix: Build Tools task → Workbench page → Pipeline

One view of where each Power Platform capability lives. The **Workbench** column is
the ad-hoc, eyes-on operator path (interactive `pac`); the **Pipeline** column is
the scheduled/repeatable path (Build Tools tasks). Most capabilities have both.

| Power Platform Build Tools task | pac verb | Workbench page | Pipeline |
|---|---|---|---|
| Install Applications | `application install` | Apps | [app-update-ring.yml](../pipelines/app-update-ring.yml) |
| Backup Environment | `admin backup` | Environment Ops | [backup-environment.yml](../pipelines/backup-environment.yml), [templates/backup-step.yml](../pipelines/templates/backup-step.yml) |
| Restore Environment | `admin restore` | Environment Ops | [restore-environment.yml](../pipelines/restore-environment.yml) |
| Copy Environment | `admin copy` | Environment Ops | [refresh-sandbox.yml](../pipelines/refresh-sandbox.yml) |
| Create Environment | `admin create` | Environment Ops | — |
| Reset Environment | `admin reset` | Environment Ops | — |
| Delete Environment | `admin delete` | Environment Ops | — |
| Assign User | `admin assign-user` | Environment Ops | — |
| Assign Group | `admin assign-group` | Environment Ops | [refresh-sandbox.yml](../pipelines/refresh-sandbox.yml) |
| Export Solution | `solution export` | Solutions | [solution-ci.yml](../pipelines/solution-ci.yml) |
| Import Solution | `solution import` | Solutions | [solution-cd.yml](../pipelines/solution-cd.yml) |
| Apply Solution Upgrade | `solution upgrade` | Solutions | via import `StageAndUpgrade` |
| Set Solution Version | `solution online-version` | Solutions | — |
| Delete Solution | `solution delete` | Solutions | — |
| Publish Customizations | `solution publish` | Solutions | via import `PublishCustomizationChanges` |
| Checker | `solution check` | Solutions | [solution-ci.yml](../pipelines/solution-ci.yml) |
| Pack Solution | `solution pack` | Solutions | [solution-ci.yml](../pipelines/solution-ci.yml) |
| Unpack Solution | `solution unpack` | Solutions | (CI variant, from-source) |
| Add Solution Component | `solution add-solution-component` | Solutions | — |
| Deploy Package | `package deploy` | Unified Packages | [deploy-unified-package.yml](../pipelines/deploy-unified-package.yml) |
| Import Data | `data import` | Data | — |
| Export Data | `data export` | Data | [data-snapshot.yml](../pipelines/data-snapshot.yml) |
| Download PAPortal | `pages download` | Power Pages | — |
| Upload PAPortal | `pages upload` | Power Pages | — |
| Download Code Site | `pages download-code-site` | Power Pages | — |
| Upload Code Site | `pages upload-code-site` | Power Pages | — |
| Install Catalog | `catalog install` | Catalog | — |
| Submit Catalog | `catalog submit` | Catalog | — |
| Catalog Status | `catalog status` | Catalog | — |
| Set Governance Config | `admin set-governance-config` (PS cmdlet) | Governance | [governance-enforce.yml](../pipelines/governance-enforce.yml), [refresh-sandbox.yml](../pipelines/refresh-sandbox.yml) |
| Update Org Settings | `env update-settings` | Governance | — |
| Who Am I | `env who` | Auth | — |
| Tool Installer | `install latest` | Auth | first task in every pipeline |
| Set Connection Variables | — | **(intentionally not in app)** | [solution-cd.yml](../pipelines/solution-cd.yml) via deployment settings files |

## Notes

- **Set Connection Variables** is deliberately pipeline-only: connection references
  and environment variables are a deployment-time concern, applied on solution
  import through `config/deployment-settings.<env>.json`. It has no ad-hoc operator
  use, so it is not a Workbench page.
- Dashes in the Pipeline column are capabilities that exist in the app but have no
  dedicated pipeline yet — they are one-off/interactive by nature (create/reset/delete
  environment, set solution version, data and pages movement, catalog). Any of them
  can be scripted later by following the same pattern: tool installer + the matching
  `PowerPlatform*@2` task under a deployment job.
- Reports has no Build Tools task; the [tenant-app-report.yml](../pipelines/tenant-app-report.yml)
  pipeline reproduces it by calling `pac` directly.

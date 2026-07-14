# Unified Developer Experience Bootstrap Script

**Automate the complete setup of Finance & Operations (F&O) development tooling on a fresh Windows VM — in one command.**

Setting up the Unified Developer Experience (F&O on Power Platform) involves installing and configuring over a dozen components across multiple tools. This script handles all of it: PAC CLI authentication, Visual Studio 2022 with the right workloads, Power Platform Tools, SQL Server LocalDB, directory structure, and more.

When it's done, you get a personalized checklist of what was installed, what to do next, and a structured log you can share if anything needs troubleshooting.

---

## Quick Start

```powershell
# Open PowerShell as Administrator, then run:
.\Bootstrap-UnifiedDev.ps1
```

The script will walk you through everything interactively. You'll need:

- Your **Dataverse environment URL** — or choose **"CreateNew"** to provision a fresh F&O environment
- About **30 minutes** (mostly waiting on Visual Studio) — add 1-3 hours if creating a new environment
- An **internet connection** to Microsoft endpoints
- **Administrator** rights on the machine

That's it. The script prompts for anything else it needs.

---

## Creating a New Environment

If you don't have a Dataverse environment yet, the script can create one for you. When prompted for environment mode, choose **CreateNew** (or pass `-EnvironmentMode CreateNew`).

### How It Works

1. The script installs the `Microsoft.PowerApps.Administration.PowerShell` module
2. You authenticate to Power Platform via browser (same as PAC CLI)
3. You select a geographic location and optional Azure region from a live API query
4. The script creates a new UDE (Unified Developer Experience) environment
5. It polls automatically until the environment is ready, then continues with the remaining phases

### Template Options

| Template | Template ID | Description |
|----------|-------------|-------------|
| **Dynamics 365 Finance** | `D365_FinOps_Finance` | Core financials (GL, AP, AR, budgeting) |
| **Dynamics 365 Supply Chain Management** | `D365_FinOps_SCM` | Manufacturing, warehousing, procurement |
| **Dynamics 365 Project Operations** | `D365_FinOps_ProjOps` | Project-based resource management |
| **Dynamics 365 Commerce** | `D365_FinOps_Commerce` | Retail and commerce (trials only) |

### Location and Region Selection

When creating a new environment, the script prompts for location and region during Phase 0 (input collection):

- **Location** (geographic): e.g., `unitedstates`, `europe`, `canada`, `asia`. Default: `unitedstates`
- **Azure Region** (optional): e.g., `eastus`, `westeurope` — specify a datacenter within the location, or leave blank for the platform default

You can pass `-PPLocation` and `-PPRegion` as CLI parameters for unattended runs. New environments are always created as **Sandbox** type.

### Display Name

- Maximum **18 characters**
- Must be **globally unique** across all Power Platform environments in your tenant
- Examples: `MyDevEnv`, `FinOps-Dev-01`, `SCM-Test`

### Provisioning Timeline

- **Typical**: 1-3 hours
- **Maximum observed**: up to 6 hours (rare, depends on region and load)
- **Default timeout**: 90 minutes — if reached, the script offers to extend the wait or exit gracefully

### Timeout and Extend-Wait

If provisioning hasn't completed when the timeout is reached, the script does NOT crash. Instead:

1. It shows the environment ID and current status
2. You can enter additional minutes to continue waiting (e.g., `60`)
3. Or press Enter to exit — the environment ID is saved to the breadcrumb file so you can re-run later with `-DataverseUrl` once the environment is ready

### Example: Create a New Environment

```powershell
# Interactive — prompts for everything
.\Bootstrap-UnifiedDev.ps1 -EnvironmentMode CreateNew

# Fully parameterized for unattended runs
.\Bootstrap-UnifiedDev.ps1 `
    -EnvironmentMode CreateNew `
    -PPTemplate D365_FinOps_Finance `
    -PPDisplayName "MyDevEnv" `
    -PPLocation unitedstates `
    -PPRegion eastus `
    -PPDemoData No `
    -PPTimeoutMinutes 120 `
    -VSEdition Enterprise
```

---

## What Gets Installed

| Component | What It Does |
|-----------|-------------|
| **PAC CLI** (Power Apps CLI) | Command-line tool for Power Platform. Used to authenticate to your Dataverse environment. |
| **Visual Studio 2022** | IDE for F&O development, installed with the .NET desktop development workload, Modeling SDK, and LocalDB runtime. |
| **Power Platform Tools for VS 2022** | Extension that connects Visual Studio to Dataverse and downloads F&O assets (metadata, cross-reference DB, etc.). |
| **SQL Server LocalDB** | Lightweight database engine used for the cross-reference database that powers IntelliSense and dependency analysis. |
| **7-Zip** *(optional)* | Fast archive extraction, useful for large metadata packages. |
| **Directory structure** | Creates the standard folder layout for custom metadata, runtime symlinks, and configuration files. |

---

## How It Works

The script runs through 10 phases in order. If a critical phase fails early (like Dataverse authentication), it stops immediately so you don't waste time waiting on a 20-minute Visual Studio install with bad credentials.

| Phase | What Happens |
|-------|-------------|
| **0. Gather Inputs** | Collects environment mode, Dataverse URL (or new environment settings), VS edition preference, auth method, and other settings. Anything you pass as a parameter is skipped in the prompts. |
| **1. Environment Provisioning** | *(CreateNew mode only)* Installs the PP Admin module, authenticates to Power Platform, creates a new Sandbox F&O environment in the location selected during Phase 0, and polls until ready. Automatically populates the Dataverse URL for subsequent phases. Skipped when using an existing environment. |
| **2. PAC CLI & Dataverse** | Installs the Power Apps CLI and authenticates to your Dataverse environment. This also primes the Windows credential cache so Visual Studio can reuse the session later. |
| **3. Pre-Flight Checks** | Validates your system: OS version, admin rights, disk space, internet connectivity, and checks for an existing Visual Studio installation. |
| **4. Download Assets** | Downloads the VS bootstrapper, Power Platform Tools VSIX, and optionally 7-Zip to a staging folder. Everything is downloaded before any installs begin. |
| **5. Visual Studio** | Installs VS 2022 (or modifies an existing installation) with the required workloads and components. |
| **6. Power Platform Tools** | Installs the Power Platform Tools VSIX extension into Visual Studio and registers it. |
| **7. LocalDB** | Creates and starts the MSSQLLocalDB instance. |
| **8. Environment Prep** | Creates the directory structure and installs 7-Zip if requested. |
| **9. Post-Validation** | Runs health checks on everything that was just installed. |

After all phases complete, the script offers to create a desktop shortcut and launch Visual Studio, then prints a detailed "What's Next" guide with your specific environment details.

---

## Parameters

You can pass any combination of parameters to skip the corresponding interactive prompts. This is useful for scripted or unattended deployments.

```powershell
.\Bootstrap-UnifiedDev.ps1 `
    -DataverseUrl "https://yourorg.crm.dynamics.com" `
    -VSEdition Enterprise `
    -AuthMethod Interactive `
    -CustomMetadataPath "C:\Customizations" `
    -InstallDGML Yes `
    -InstallSevenZip Yes
```

### All Parameters

| Parameter | Required | Description |
|-----------|----------|-------------|
| `-EnvironmentMode` | No | `Existing` (default) to use an existing Dataverse URL, or `CreateNew` to provision a new F&O environment |
| `-PPTemplate` | No | Dynamics 365 template for new environment. Accepts friendly names (e.g., `Dynamics 365 Finance`) or template IDs (e.g., `D365_FinOps_Finance`). Default: `Dynamics 365 Finance` |
| `-PPDisplayName` | No | Display name for the new environment (max 18 characters, must be globally unique) |
| `-PPLocation` | No | Geographic location (e.g., `unitedstates`, `europe`). Default: `unitedstates` |
| `-PPRegion` | No | Azure region within the location (e.g., `eastus`, `westeurope`). Leave blank for default |
| `-PPDemoData` | No | Include demo data: `Yes` or `No` (default) |
| `-PPTimeoutMinutes` | No | Provisioning timeout in minutes. Default: `90` |
| `-DataverseUrl` | Yes* | Your Dataverse environment URL (e.g., `https://yourorg.crm.dynamics.com`). *Not required when using `-EnvironmentMode CreateNew` |
| `-VSEdition` | No | `Community` (free), `Professional`, or `Enterprise`. Default: `Community` |
| `-VSInstallPath` | No | Override the default Visual Studio installation path |
| `-AuthMethod` | No | `Interactive` (browser popup), `DeviceCode` (headless/remote), or `ServicePrincipal` (automation). Default: `Interactive` |
| `-AppId` | No | Application (Client) ID — required for ServicePrincipal auth |
| `-ClientSecret` | No | Client secret — required for ServicePrincipal auth |
| `-TenantId` | No | Azure AD Tenant ID — required for ServicePrincipal auth |
| `-CustomMetadataPath` | No | Path for your custom X++ metadata folder. Default: `C:\Customizations` |
| `-CrossRefDBServer` | No | Cross-reference database server. Default: `(LocalDB)\MSSQLLocalDB` |
| `-InstallDGML` | No | Install optional DGML Editor for dependency graphs. Default: `Yes` |
| `-InstallSevenZip` | No | Install 7-Zip. Default: `Yes` |
| `-ProxyServer` | No | Proxy server URL for all downloads (leave blank if none) |
| `-SkipOptionalComponents` | No | Skip DGML and 7-Zip installation |
| `-Verify` | No | Run only the post-validation health checks (skip all installation phases) |
| `-Reset` | No | Uninstall everything the script installed and clean up for a fresh re-run |

---

## Authentication Methods

The script authenticates to Dataverse in Phase 2 using the PAC CLI. Choose the method that fits your scenario:

### Interactive (default)
A browser window opens and you sign in with your Microsoft account. This is the simplest option for a developer sitting at the machine.

### Device Code
Displays a code and a URL (`https://microsoft.com/devicelogin`). You enter the code on any browser, on any device. This is ideal for remote desktop sessions where a browser popup might not work.

### Service Principal
Uses an Azure AD app registration (App ID + Client Secret + Tenant ID). This is for automated deployments where no human is present to sign in.

---

## After the Script Finishes

The bootstrap script gets you about 90% of the way there. The remaining steps happen inside Visual Studio and require interactive authentication:

1. **Open Visual Studio 2022** (the script can launch it for you)
2. Go to **Tools > Download Dynamics 365 FinOps Assets**
3. In the login dialog:
   - Authentication Type: select **Office 365**
   - Check the box **"Display list of available organizations"**
   - Sign in with your credentials
4. From the organization list, select the **same environment** you used for the Dataverse URL
5. Click **OK** to download F&O assets

Visual Studio will then automatically:
- Download the F&O extension, system metadata, cross-reference DB backup, and trace tools
- Install the Dynamics 365 F&O VSIX extension
- Extract metadata to `PackagesLocalDirectory`
- Restore the cross-reference database to LocalDB
- Create runtime symlinks and configuration files

You can monitor progress in the **VS Output pane** (View > Output). When it's done, go to **View > Application Explorer** to confirm everything is working.

---

## Verify Mode

Run the health checks without installing anything:

```powershell
.\Bootstrap-UnifiedDev.ps1 -Verify
```

This checks:
- PAC CLI installed and authenticated
- Visual Studio 2022 with required workloads
- Power Platform Tools extension detected
- LocalDB instance running
- 7-Zip available
- All directories present
- Sufficient disk space

Useful after a failed run, a system change, or just to confirm the current state of the machine.

---

## Reset Mode

Remove everything the script installed and return the machine to a pre-bootstrap state:

```powershell
.\Bootstrap-UnifiedDev.ps1 -Reset
```

This removes:
- PAC CLI authentication profiles
- Power Platform Tools VSIX extension
- VS 2022 workloads and components added by the script
- LocalDB MSSQLLocalDB instance
- 7-Zip
- Created directories (`C:\Customizations`, Dynamics365 assets, etc.)
- Desktop shortcuts
- The breadcrumb file

**What it does NOT remove:**
- Visual Studio 2022 itself (uninstalling VS is heavyweight and may affect other projects)

Reset requires confirmation and will only run if the script has been successfully run at least once on the machine (tracked via a breadcrumb file at `%LOCALAPPDATA%\UnifiedDevBootstrap\last-run.json`).

---

## Logs

Every run produces two log files in `C:\Temp\`:

| File | Purpose |
|------|---------|
| `UnifiedDevBootstrap-<timestamp>.log` | Structured log with timestamps, severity levels, and phase markers. This is the one to read and share. |
| `UnifiedDevBootstrap-<timestamp>.transcript.txt` | Raw PowerShell transcript capturing everything written to the console, including interactive prompts. |

The structured log includes:
- System information (OS, PowerShell version, .NET version, hostname, user)
- Every action taken with timestamps and status (`OK`, `WARN`, `ERROR`, `SKIP`)
- Download progress and file hashes (SHA256)
- Exit codes from all external processes
- Phase banners with elapsed times
- Summary table at the end

Sensitive values (client secrets, tokens) are automatically masked as `********` in all log output.

---

## Configuration

All default values, URLs, component IDs, and paths are defined in `config\defaults.json`. You can modify this file to:

- Change default paths (metadata folder, log directory, staging directory)
- Update download URLs if Microsoft changes them
- Add or remove VS components and workloads
- Adjust disk space thresholds
- Customize prompt text and defaults
- Configure environment provisioning defaults (timeout, poll interval, template map, common locations)

The script reads this file at startup and uses it as the source of truth for all configurable values.

---

## Project Structure

```
UnifiedDevBootstrap/
├── Bootstrap-UnifiedDev.ps1          # Main script — run this
├── config/
│   └── defaults.json                 # All configurable values
├── modules/
│   ├── Logger.psm1                   # Logging, progress bars, spinners
│   ├── UserInputs.psm1              # Interactive prompt collection
│   ├── PPEnvironmentSetup.psm1      # Power Platform environment provisioning
│   ├── PacCliSetup.psm1             # PAC CLI install & Dataverse auth
│   ├── PreFlightChecks.psm1         # System validation
│   ├── Downloader.psm1              # Asset downloads with validation
│   ├── VSInstaller.psm1             # VS 2022 install/modify
│   ├── VSExtensions.psm1            # Power Platform Tools VSIX
│   ├── LocalDBSetup.psm1            # SQL Server LocalDB setup
│   ├── EnvironmentPrep.psm1         # Directory creation & 7-Zip
│   └── PostValidation.psm1          # Post-setup health checks
├── PLAN.md                           # Original design specification
└── README.md                         # This file
```

---

## Requirements

| Requirement | Detail |
|-------------|--------|
| **OS** | Windows 10 or Windows 11 (Windows Server 2019+ also supported) |
| **PowerShell** | Version 5.1 or later (ships with Windows 10/11) |
| **Privileges** | Must run as Administrator |
| **Disk Space** | Minimum 16 GB free (30 GB recommended — metadata packages can be large) |
| **Internet** | Access to `visualstudio.microsoft.com`, `marketplace.visualstudio.com`, `aka.ms`, and your Dataverse environment |
| **Credentials** | A user account (or service principal) with access to the target Dataverse environment |
| **For CreateNew mode** | Power Platform Admin or Environment Maker role, and a Dynamics 365 license matching the selected template |

---

## Troubleshooting

### Visual Studio login doesn't pre-populate credentials
Sign in manually with the same account you used for PAC CLI authentication. The PAC CLI session primes the Windows Web Account Manager (WAM) cache, but some configurations may not carry over.

### Power Platform Tools extension doesn't appear in VS menus
- Restart Visual Studio after installation
- Check **Extensions > Manage Extensions** for "Power Platform Tools"
- If not listed, run `.\Bootstrap-UnifiedDev.ps1 -Verify` to check detection
- As a fallback, install manually from [VS Marketplace](https://marketplace.visualstudio.com/items?itemName=microsoft-IsvExpTools.PowerPlatformToolsVS2022)

### "Download Dynamics 365 FinOps Assets" menu item is missing
This menu item comes from the Power Platform Tools extension. If the extension is installed but the menu item is missing, try:
1. Closing and reopening Visual Studio
2. Running `devenv /updateconfiguration` from a command prompt
3. Checking **Tools > Options > Power Platform Tools** for extension settings

### Script fails at Dataverse authentication
- Double-check your Dataverse URL format: `https://yourorg.crm.dynamics.com`
- Make sure you can reach the URL in a browser
- If using a VPN or proxy, pass `-ProxyServer "http://proxy:port"`
- For remote desktop sessions, try `-AuthMethod DeviceCode`

### VS installation takes a very long time
This is normal. A fresh Visual Studio install can take 15-30 minutes depending on network speed and disk performance. The script shows a spinner with elapsed time so you know it's still working.

### Reset mode hangs or fails
- Make sure Visual Studio is completely closed before running Reset
- If a directory removal hangs, close any File Explorer windows or applications that might have files open in those directories
- Check the log file for the specific step that failed

### Script won't run — execution policy error
Run this command first, then retry:
```powershell
Set-ExecutionPolicy -ExecutionPolicy RemoteSigned -Scope CurrentUser
```

### Environment provisioning fails with "insufficient capacity"
Your tenant may not have enough Dataverse/F&O add-on capacity. Check the Power Platform admin center under **Resources > Capacity** to verify available storage and compute. Contact your Power Platform admin or purchase additional capacity.

### Environment provisioning fails with "license" error
Ensure your tenant has the appropriate Dynamics 365 license for the selected template. For example, `D365_FinOps_Finance` requires a Dynamics 365 Finance license. Trial environments require a Dynamics 365 trial license.

### Environment provisioning times out
F&O environment provisioning can take 1-3 hours (up to 6 in rare cases). If the script times out:
1. Note the **Environment ID** shown in the output
2. Check progress in the [Power Platform admin center](https://admin.powerplatform.microsoft.com)
3. Once the environment shows as "Ready", find the Dataverse URL and re-run the script:
   ```powershell
   .\Bootstrap-UnifiedDev.ps1 -DataverseUrl "https://yournewenv.crm.dynamics.com"
   ```

### Location or region selection shows no options
If the live API query fails, the script falls back to a hardcoded list of common locations. If you know your desired location, bypass the menu entirely:
```powershell
.\Bootstrap-UnifiedDev.ps1 -EnvironmentMode CreateNew -PPLocation europe -PPRegion westeurope
```

---

## Design Principles

- **Idempotent**: Safe to run multiple times. The script checks what's already installed and skips components that are present.
- **Fail-fast**: Dataverse authentication happens early (Phase 2) before the expensive Visual Studio install. If your credentials don't work, you find out in the first minute, not after a 20-minute wait.
- **Pre-download**: All assets are downloaded to a staging folder before any installations begin. This means a network failure during download won't leave you with a half-installed system.
- **Non-destructive**: The script never removes or downgrades existing installations. It only adds what's needed.
- **Transparent**: Every action is logged with timestamps and exit codes. No silent failures — if something goes wrong, the log tells you exactly what happened and where.
- **Configurable**: All URLs, paths, component IDs, and defaults live in `config\defaults.json`. Nothing is hardcoded in the script logic.

---

## Useful PAC CLI Commands

After the bootstrap, you can use these commands to manage your environment:

```powershell
pac env who                    # Show current connected environment
pac auth list                  # List all auth profiles
pac env list                   # List all available environments
pac solution list              # List solutions in current environment
pac auth create --environment https://yourorg.crm.dynamics.com   # Connect to a different environment
```

---

## Support

**Lane Swenka** | Principal Program Manager | Managed Platform | Microsoft
Email: lane.swenka@microsoft.com

When reporting issues, please include:
- The structured log file from `C:\Temp\UnifiedDevBootstrap-*.log`
- The output of `.\Bootstrap-UnifiedDev.ps1 -Verify`
- Your Windows version (`winver`)

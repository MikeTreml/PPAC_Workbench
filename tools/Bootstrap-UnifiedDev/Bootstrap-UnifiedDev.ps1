#Requires -Version 5.1
#Requires -RunAsAdministrator
<#
#======================================================================
#
#     ██████╗ ██████╗  ██████╗ ██████╗
#    ██╔═══██╗██╔══██╗██╔═══██╗██╔══██╗
#    ██║   ██║██║  ██║██║   ██║██████╔╝
#    ██║   ██║██║  ██║██║   ██║██╔═══╝
#    ╚██████╔╝██████╔╝╚██████╔╝██║
#     ╚═════╝ ╚═════╝  ╚═════╝ ╚═╝
#
#    One Dynamics One Platform
#
#    Lane Swenka | Principal Program Manager | Managed Platform | Microsoft
#    Email: lane.swenka@microsoft.com
#
#======================================================================

.SYNOPSIS
    Unified Developer Experience Bootstrap Script (ODOP)
.DESCRIPTION
    Automates the setup of the Unified Developer Experience (Finance & Operations on
    Power Platform) tooling on fresh Windows VMs. Installs PAC CLI, Visual Studio 2022,
    Power Platform Tools, LocalDB, 7-Zip, and creates the required directory structure.
.PARAMETER EnvironmentMode
    Existing (use an existing Dataverse URL) or CreateNew (provision a new F&O environment).
.PARAMETER PPTemplate
    Dynamics 365 template for new environment: D365_FinOps_Finance, D365_FinOps_SCM, D365_FinOps_ProjOps, or D365_FinOps_Commerce.
.PARAMETER PPDisplayName
    Display name for the new environment (max 18 characters, must be globally unique).
.PARAMETER PPLocation
    Geographic location for the new environment (e.g. unitedstates, europe). Bypasses interactive selection.
.PARAMETER PPRegion
    Azure region within the location (e.g. eastus). Bypasses interactive selection.
.PARAMETER PPDemoData
    Include demo data in the new environment (Yes/No).
.PARAMETER PPTimeoutMinutes
    Provisioning timeout in minutes. F&O environments typically take 60-180 minutes. Default: 90.
.PARAMETER DataverseUrl
    The Dataverse environment URL (e.g. https://yourorg.crm.dynamics.com).
.PARAMETER VSEdition
    Visual Studio 2022 edition: Community, Professional, or Enterprise.
.PARAMETER VSInstallPath
    Override the Visual Studio installation path.
.PARAMETER InstallDGML
    Install the optional DGML Editor component (Yes/No).
.PARAMETER CustomMetadataPath
    Path for custom X++ metadata (ModelStoreFolder).
.PARAMETER CrossRefDBServer
    Cross-reference database server string.
.PARAMETER InstallSevenZip
    Install 7-Zip (Yes/No).
.PARAMETER AuthMethod
    PAC CLI auth method: Interactive, DeviceCode, or ServicePrincipal.
.PARAMETER AppId
    Application (Client) ID for service principal auth.
.PARAMETER ClientSecret
    Client secret for service principal auth.
.PARAMETER TenantId
    Azure AD Tenant ID for service principal auth.
.PARAMETER ProxyServer
    Proxy server URL for all downloads.
.PARAMETER SkipOptionalComponents
    Skip all optional components (DGML, 7-Zip).
.PARAMETER Verify
    Run only post-validation checks (skip installation phases).
.PARAMETER Reset
    Uninstalls PAC CLI, removes auth profiles, removes created directories, deletes
    LocalDB instance, removes 7-Zip, and cleans the staging folder. Use this to return
    the machine to a pre-bootstrap state for clean re-testing. Does NOT uninstall
    Visual Studio or the Power Platform Tools VSIX (those are too heavyweight).
.EXAMPLE
    .\Bootstrap-UnifiedDev.ps1
    Interactive run - prompts for all required values.
.EXAMPLE
    .\Bootstrap-UnifiedDev.ps1 -DataverseUrl "https://myorg.crm.dynamics.com" -VSEdition Enterprise
    Parameterized run with specified Dataverse URL and VS edition.
.EXAMPLE
    .\Bootstrap-UnifiedDev.ps1 -EnvironmentMode CreateNew -PPTemplate D365_FinOps_Finance -PPDisplayName "MyDevEnv" -PPLocation unitedstates
    Create a new F&O environment and continue with bootstrap setup.
.EXAMPLE
    .\Bootstrap-UnifiedDev.ps1 -Verify
    Run only post-validation health checks.
.EXAMPLE
    .\Bootstrap-UnifiedDev.ps1 -Reset
    Uninstall everything the script installed (except VS) for a clean re-run.
#>
[CmdletBinding()]
param(
    [ValidateSet('Existing', 'CreateNew')]
    [string]$EnvironmentMode,
    [string]$PPTemplate,
    [string]$PPDisplayName,
    [string]$PPLocation,
    [string]$PPRegion,
    [ValidateSet('Yes', 'No')]
    [string]$PPDemoData,
    [int]$PPTimeoutMinutes,
    [string]$DataverseUrl,
    [ValidateSet('Community', 'Professional', 'Enterprise')]
    [string]$VSEdition,
    [string]$VSInstallPath,
    [ValidateSet('Yes', 'No')]
    [string]$InstallDGML,
    [string]$CustomMetadataPath,
    [string]$CrossRefDBServer,
    [ValidateSet('Yes', 'No')]
    [string]$InstallSevenZip,
    [ValidateSet('Interactive', 'DeviceCode', 'ServicePrincipal')]
    [string]$AuthMethod,
    [string]$AppId,
    [string]$ClientSecret,
    [string]$TenantId,
    [string]$ProxyServer,
    [switch]$SkipOptionalComponents,
    [switch]$Verify,
    [switch]$Reset
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# ---------------------------------------------------------------------------
# Module Imports
# ---------------------------------------------------------------------------
$scriptRoot = $PSScriptRoot
$modulesPath = Join-Path $scriptRoot 'modules'

Import-Module (Join-Path $modulesPath 'Logger.psm1') -Force
Import-Module (Join-Path $modulesPath 'UserInputs.psm1') -Force
Import-Module (Join-Path $modulesPath 'PPEnvironmentSetup.psm1') -Force
Import-Module (Join-Path $modulesPath 'PacCliSetup.psm1') -Force
Import-Module (Join-Path $modulesPath 'PreFlightChecks.psm1') -Force
Import-Module (Join-Path $modulesPath 'Downloader.psm1') -Force
Import-Module (Join-Path $modulesPath 'VSInstaller.psm1') -Force
Import-Module (Join-Path $modulesPath 'VSExtensions.psm1') -Force
Import-Module (Join-Path $modulesPath 'LocalDBSetup.psm1') -Force
Import-Module (Join-Path $modulesPath 'EnvironmentPrep.psm1') -Force
Import-Module (Join-Path $modulesPath 'PostValidation.psm1') -Force
Import-Module (Join-Path $modulesPath 'FnOAssetSetup.psm1') -Force

# ---------------------------------------------------------------------------
# Load Configuration
# ---------------------------------------------------------------------------
$configPath = Join-Path $scriptRoot 'config\defaults.json'
if (-not (Test-Path $configPath)) {
    Write-Error "Configuration file not found: $configPath"
    exit 1
}
$config = Get-Content $configPath -Raw | ConvertFrom-Json

# ---------------------------------------------------------------------------
# Breadcrumb directory — tracks that the script was run and preserves user inputs
# ---------------------------------------------------------------------------
$script:BreadcrumbDir = Join-Path $env:LOCALAPPDATA 'UnifiedDevBootstrap'
$script:BreadcrumbFile = Join-Path $script:BreadcrumbDir 'last-run.json'

function Save-Breadcrumb {
    <#
    .SYNOPSIS
        Saves a breadcrumb file recording that the script was run, with user inputs.
    #>
    param([hashtable]$UserInputs)

    if (-not (Test-Path $script:BreadcrumbDir)) {
        New-Item -ItemType Directory -Path $script:BreadcrumbDir -Force | Out-Null
    }

    # Build a safe copy — exclude secrets
    $safeInputs = @{}
    foreach ($key in $UserInputs.Keys) {
        if ($key -eq 'ClientSecret') { continue }
        $safeInputs[$key] = $UserInputs[$key]
    }

    $breadcrumb = @{
        ScriptVersion = $config.scriptVersion
        RunDate       = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
        Hostname      = $env:COMPUTERNAME
        User          = "$env:USERDOMAIN\$env:USERNAME"
        UserInputs    = $safeInputs
    }

    $breadcrumb | ConvertTo-Json -Depth 4 | Out-File -FilePath $script:BreadcrumbFile -Encoding UTF8 -Force
    Write-Log -Level DEBUG -Message "Breadcrumb saved to $($script:BreadcrumbFile)"
}

function Test-Breadcrumb {
    <#
    .SYNOPSIS
        Returns $true if a breadcrumb file exists (script was previously run).
    #>
    return (Test-Path $script:BreadcrumbFile)
}

function Get-Breadcrumb {
    <#
    .SYNOPSIS
        Reads and returns the breadcrumb data, or $null.
    #>
    if (Test-Path $script:BreadcrumbFile) {
        try {
            return (Get-Content $script:BreadcrumbFile -Raw | ConvertFrom-Json)
        }
        catch { return $null }
    }
    return $null
}

# ---------------------------------------------------------------------------
# Helper Functions (must be defined before execution code)
# ---------------------------------------------------------------------------
function Write-NextStepsGuide {
    <#
    .SYNOPSIS
        Prints the personalized "what to do next" guide.
    #>
    param(
        [hashtable]$OrgInfo,
        [hashtable]$UserInputs,
        [PSObject]$Config,
        [hashtable[]]$PhaseResults,
        [bool]$VSLaunching = $false,
        [hashtable]$FnODownloadResult
    )

    $friendlyName = if ($OrgInfo) { $OrgInfo['FriendlyName'] } else { '<your environment>' }
    $orgUrl = if ($OrgInfo) { $OrgInfo['OrgUrl'] } else { $UserInputs['DataverseUrl'] }
    $userEmail = if ($OrgInfo) { $OrgInfo['UserEmail'] } else { '<your account>' }

    $completedItems = @()
    $failedItems = @()

    # Build completed/failed lists from phase results
    $phaseChecks = @(
        @{ Phase = 2; Text = '.NET 10 SDK installed' }
        @{ Phase = 2; Text = 'PAC CLI installed and authenticated' }
        @{ Phase = 2; Text = "Connected to: $friendlyName ($orgUrl)" }
        @{ Phase = 2; Text = "Authenticated as: $userEmail" }
        @{ Phase = 5; Text = "Visual Studio 2022 $($UserInputs['VSEdition']) installed with required components" }
        @{ Phase = 6; Text = 'Power Platform Tools for Visual Studio installed' }
        @{ Phase = 7; Text = 'SQL Server LocalDB running and validated' }
        @{ Phase = 8; Text = '7-Zip installed' }
        @{ Phase = 8; Text = "Custom metadata folder created: $($UserInputs['CustomMetadataPath'])" }
        @{ Phase = 2; Text = 'WAM session primed (VS login should be seamless)' }
    )

    # Add environment provisioning check if CreateNew mode was used
    if ($UserInputs -and $UserInputs['EnvironmentMode'] -eq 'CreateNew') {
        $phaseChecks = @(@{ Phase = 1; Text = "New F&O environment provisioned: $friendlyName" }) + $phaseChecks
    }

    foreach ($item in $phaseChecks) {
        $phaseResult = $PhaseResults | Where-Object { $_.PhaseNumber -eq $item.Phase } | Select-Object -First 1
        if ($phaseResult -and $phaseResult.Status -eq 'OK') {
            $completedItems += $item.Text
        }
        else {
            $failedItems += $item.Text
        }
    }

    $guide = @"

=====================================================================
  WHAT'S NEXT
=====================================================================

  ALREADY DONE (by this script):
"@

    foreach ($item in $completedItems) {
        $guide += "`n  + $item"
    }

    if ($failedItems.Count -gt 0) {
        $guide += "`n`n  NEEDS ATTENTION:"
        foreach ($item in $failedItems) {
            $guide += "`n  - $item"
        }
    }

    $fnoAutomated = $FnODownloadResult -and $FnODownloadResult.Status -eq 'Automated'

    if ($fnoAutomated) {
        $guide += @"


  REMAINING STEPS (F&O asset download was auto-triggered):
  -----------------------------------------------

  STEP 1: Complete the F&O asset download
  1. Visual Studio 2022 is opening with the asset download command
  2. When VS loads, a login dialog will appear
"@
    }
    elseif ($VSLaunching) {
        $guide += @"


  REMAINING STEPS (Visual Studio is launching):
  -----------------------------------------------

  STEP 1: Download Dynamics 365 FinOps Assets
  1. Visual Studio 2022 is opening now
  2. Once loaded, go to: Tools > Download Dynamics 365 FinOps Assets
"@
    }
    else {
        $guide += @"


  REMAINING STEPS (Visual Studio - interactive):
  -----------------------------------------------

  STEP 1: Connect Visual Studio to your Dataverse environment
  1. Launch Visual Studio 2022
  2. Go to: Tools > Download Dynamics 365 FinOps Assets
"@
    }

    $guide += @"

  3. In the login dialog:
     a. Authentication Type: select "Office 365"
     b. Check the box "Display list of available organizations"
     c. Sign in with your credentials ($userEmail)
     d. If prompted for MFA, complete the MFA challenge
  4. From the organization list, select: $friendlyName
     (This should match your Dataverse URL: $orgUrl)
  5. Click OK when prompted to download F&O extension and metadata

  STEP 2: Wait for asset download + auto-setup
  6. Monitor progress in the VS Output pane (View > Output)
     Assets will download to:
       %LOCALAPPDATA%\Microsoft\Dynamics365\<version>\
     This includes:
       - Microsoft.Dynamics.FinOps.ToolsVS2022.vsix  (F&O extension)
       - PackagesLocalDirectory.zip                    (system metadata)
       - DYNAMICSXREFDB.bak                            (cross-ref DB backup)
       - TraceParser.msi                               (perf trace tool)
  7. "Auto setup for Dynamics 365" is ON by default (Tools > Options >
     Power Platform Tools). After download, it will automatically:
       + Install the F&O VSIX extension
       + Extract metadata to PackagesLocalDirectory
       + Restore the cross-reference DB to LocalDB
       + Create XPPConfig and RuntimeSymLinks

  STEP 3: Verify
  8. Restart Visual Studio if prompted
  9. Go to View > Application Explorer
     - You should see the Application Explorer window
     - If not visible, go to Extensions > Dynamics 365 > Infolog first
  10. You're ready to build, deploy, debug, and test X++ modules!

  TROUBLESHOOTING:
  - If VS login doesn't pre-populate: sign in manually with the same
    account you used for PAC CLI ($userEmail)
  - If auto-setup doesn't run: check VS Output pane for errors
  - If Application Explorer is missing: restart VS, then check
    Extensions > Dynamics 365 > Infolog
  - Run this script again with -Verify to re-check all components
  - Structured log: $(Get-LogFilePath)
  - Raw transcript:  $(Get-TranscriptFilePath)
  - Share these files when requesting support.

  USEFUL PAC CLI COMMANDS:
  - pac env who                   -> Show current connected environment
  - pac auth list                 -> List all auth profiles
  - pac env list                  -> List all available environments
  - pac solution list             -> List solutions in current environment

=====================================================================
"@

    Write-Host $guide -ForegroundColor Green

    # Also write to log file
    $logFile = Get-LogFilePath
    if ($logFile) {
        $guide | Out-File -FilePath $logFile -Append -Encoding UTF8
    }
}

# ---------------------------------------------------------------------------
# Initialize Logging
# ---------------------------------------------------------------------------
$logDir = [System.Environment]::ExpandEnvironmentVariables($config.paths.logDir)
$logInfo = Initialize-Logging -LogDirectory $logDir -TotalPhases 10

# ---------------------------------------------------------------------------
# Phase tracking
# ---------------------------------------------------------------------------
$phaseResults = @()
$scriptStopwatch = [System.Diagnostics.Stopwatch]::StartNew()

$totalPhases = 10
$phaseNames = @(
    'User Inputs',
    'Environment Provisioning',
    '.NET SDK, PAC CLI & Dataverse',
    'Pre-Flight Checks',
    'Download Assets',
    'Visual Studio Installation',
    'Power Platform Tools VSIX',
    'SQL Server LocalDB',
    'Directory Setup & Environment',
    'Post-Setup Verification'
)

# Shared state between phases
$userInputs = $null
$provisionResult = $null
$orgInfo = $null
$preFlightResults = $null
$downloads = $null
$vsResult = $null

# ---------------------------------------------------------------------------
# Reset mode — uninstall everything for clean re-testing
# ---------------------------------------------------------------------------
if ($Reset) {
    # Guard: only allow reset if the script was previously run on this machine
    if (-not (Test-Breadcrumb)) {
        Write-Log -Level ERROR -Message 'Reset aborted: No record of a previous bootstrap run on this machine.'
        Write-Host ''
        Write-Host '  The bootstrap script has never been run on this machine.' -ForegroundColor Red
        Write-Host '  Running -Reset without a prior bootstrap could break your VS installation' -ForegroundColor Red
        Write-Host '  or remove components that were not installed by this script.' -ForegroundColor Red
        Write-Host ''
        Write-Host '  If you are sure you want to reset, run the bootstrap script normally first,' -ForegroundColor Yellow
        Write-Host '  then use -Reset afterward.' -ForegroundColor Yellow
        Write-Host ''
        Complete-Logging
        exit 1
    }

    $previousRun = Get-Breadcrumb
    if ($previousRun) {
        Write-Log -Level INFO -Message "Previous run detected: $($previousRun.RunDate) by $($previousRun.User)"
    }

    Write-Log -Level WARN -Message '=== RESET MODE: Removing all bootstrap-installed components ==='
    Write-Host ''
    Write-Host '  This will remove:' -ForegroundColor Yellow
    Write-Host '    - PAC CLI and all auth profiles' -ForegroundColor Yellow
    Write-Host '    - Power Platform Tools VSIX from Visual Studio' -ForegroundColor Yellow
    Write-Host '    - VS components added by this script (ModelingSDK, LocalDB, DGML)' -ForegroundColor Yellow
    Write-Host '    - 7-Zip (if installed via winget)' -ForegroundColor Yellow
    Write-Host '    - LocalDB MSSQLLocalDB instance' -ForegroundColor Yellow
    Write-Host '    - Created directories (Customizations, Dynamics365 dirs)' -ForegroundColor Yellow
    Write-Host '    - Staging folder (downloaded installers)' -ForegroundColor Yellow
    Write-Host '    - Visual Studio 2022 taskbar shortcut' -ForegroundColor Yellow
    Write-Host ''
    Write-Host '  This will NOT remove:' -ForegroundColor Cyan
    Write-Host '    - Visual Studio 2022 itself (only the components this script added)' -ForegroundColor Cyan
    Write-Host '    - .NET 10 SDK (shared system component)' -ForegroundColor Cyan
    Write-Host ''
    $confirm = Read-Host '  Type "yes" to confirm reset'

    if ($confirm -ne 'yes') {
        Write-Log -Level INFO -Message 'Reset cancelled by user'
        Complete-Logging
        exit 0
    }

    Write-Log -Level ACTION -Message 'Starting reset...'

    # 1. PAC CLI
    Write-Log -Level INFO -Message '--- Resetting PAC CLI ---'
    try { Reset-PacCli } catch { Write-Log -Level WARN -Message "PAC CLI reset: $($_.Exception.Message)" }

    # 2. LocalDB instance — MUST run BEFORE VS component removal, which removes sqllocaldb.exe
    Write-Log -Level INFO -Message '--- Removing LocalDB instance ---'
    $env:PATH = [System.Environment]::GetEnvironmentVariable('PATH', 'Machine') + ';' + [System.Environment]::GetEnvironmentVariable('PATH', 'User')
    $sqlLocalDb = Get-Command 'sqllocaldb' -ErrorAction SilentlyContinue
    if ($sqlLocalDb) {
        try {
            & sqllocaldb stop MSSQLLocalDB 2>&1 | Out-Null
            & sqllocaldb delete MSSQLLocalDB 2>&1 | Out-Null
            Write-Log -Level OK -Message 'LocalDB MSSQLLocalDB instance deleted'
        }
        catch { Write-Log -Level WARN -Message "LocalDB reset: $($_.Exception.Message)" }
    }
    else {
        Write-Log -Level SKIP -Message 'sqllocaldb not found, skipping'
    }

    # 3. Power Platform Tools VSIX
    Write-Log -Level INFO -Message '--- Removing Power Platform Tools VSIX ---'
    # Check for running VS first
    $devenvProcs = Get-Process -Name 'devenv' -ErrorAction SilentlyContinue
    if ($devenvProcs) {
        Write-Log -Level WARN -Message 'Visual Studio is running. Please close it for VSIX removal.'
        Write-Host '  Close all Visual Studio windows and press Enter...' -ForegroundColor Yellow
        Read-Host
    }

    $vsInstallPath = Get-VSInstallPath
    if ($vsInstallPath) {
        $vsixInstaller = Join-Path $vsInstallPath 'Common7\IDE\VSIXInstaller.exe'
        if (Test-Path $vsixInstaller) {
            $vsixId = $config.vsExtensions.powerPlatformTools.marketplaceId
            Write-Log -Level ACTION -Message "Uninstalling VSIX: $vsixId"
            try {
                $result = Start-ProcessWithSpinner `
                    -FilePath $vsixInstaller `
                    -ArgumentList @('/quiet', '/uninstall:74dabc45-79ee-405e-bd3b-1bdcce2176cd') `
                    -DisplayName 'PP Tools VSIX uninstall'
                Write-Log -Level DEBUG -Message "VSIXInstaller uninstall exit code: $($result.ExitCode)"
                if ($result.ExitCode -eq 0) {
                    Write-Log -Level OK -Message 'Power Platform Tools VSIX uninstalled'
                }
                elseif ($result.ExitCode -eq 1002 -or $result.ExitCode -eq 2003) {
                    # 1002 = extension not installed, 2003 = not found
                    Write-Log -Level SKIP -Message 'Power Platform Tools VSIX was not installed'
                }
                else {
                    Write-Log -Level WARN -Message "VSIX uninstall returned exit code $($result.ExitCode)"
                }
            }
            catch { Write-Log -Level WARN -Message "VSIX uninstall failed: $($_.Exception.Message)" }
        }
        else {
            Write-Log -Level SKIP -Message 'VSIXInstaller.exe not found'
        }

        # 4. Remove VS components added by this script
        # Use setup.exe (the CLI engine) from the VS Installer folder — NOT vs_installer.exe (the UI launcher).
        # vs_installer.exe returns exit code 87 for CLI args.
        Write-Log -Level INFO -Message '--- Removing VS components added by bootstrap ---'
        $vsSetupPath = Join-Path "${env:ProgramFiles(x86)}" 'Microsoft Visual Studio\Installer\setup.exe'
        if (-not (Test-Path $vsSetupPath)) {
            $vsSetupPath = Join-Path $env:ProgramFiles 'Microsoft Visual Studio\Installer\setup.exe'
        }

        if (Test-Path $vsSetupPath) {
            # Note: setup.exe does NOT support --wait (that's bootstrapper-only).
            # Start-ProcessWithSpinner already waits for the process to exit.
            $removeArgs = @('modify', '--installPath', "`"$vsInstallPath`"", '--passive', '--norestart')
            foreach ($comp in $config.visualStudio.components) {
                $removeArgs += @('--remove', $comp)
            }
            foreach ($opt in $config.visualStudio.optionalComponents) {
                $removeArgs += @('--remove', $opt)
            }
            foreach ($wl in $config.visualStudio.workloads) {
                $removeArgs += @('--remove', $wl)
            }

            Write-Log -Level ACTION -Message 'Removing VS workloads/components...'
            Write-Log -Level DEBUG -Message "setup.exe path: $vsSetupPath"
            Write-Log -Level DEBUG -Message "Arguments: $($removeArgs -join ' ')"
            try {
                $result = Start-ProcessWithSpinner `
                    -FilePath $vsSetupPath `
                    -ArgumentList $removeArgs `
                    -DisplayName 'VS component removal'
                Write-Log -Level DEBUG -Message "setup.exe modify --remove exit code: $($result.ExitCode)"
                if ($result.ExitCode -eq 0 -or $result.ExitCode -eq 3010) {
                    Write-Log -Level OK -Message 'VS components removed'
                }
                else {
                    Write-Log -Level WARN -Message "VS modify --remove returned exit code $($result.ExitCode). Components may not have been present."
                }
            }
            catch { Write-Log -Level WARN -Message "VS component removal failed: $($_.Exception.Message)" }
        }
        else {
            Write-Log -Level SKIP -Message 'VS Installer setup.exe not found. Cannot remove VS components.'
        }
    }
    else {
        Write-Log -Level SKIP -Message 'No Visual Studio installation found'
    }

    # 5. 7-Zip
    Write-Log -Level INFO -Message '--- Removing 7-Zip ---'
    $winget = Get-Command 'winget' -ErrorAction SilentlyContinue
    if ($winget) {
        try {
            $result = Start-ProcessWithSpinner `
                -FilePath 'winget' `
                -ArgumentList @('uninstall', '--id', '7zip.7zip', '--silent') `
                -DisplayName '7-Zip uninstall'
            Write-Log -Level DEBUG -Message "7-Zip uninstall exit code: $($result.ExitCode)"
        }
        catch { Write-Log -Level WARN -Message "7-Zip uninstall: $($_.Exception.Message)" }
    }
    $sevenZipDir = 'C:\Program Files\7-Zip'
    if (Test-Path $sevenZipDir) {
        Remove-Item -Path $sevenZipDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Log -Level OK -Message "Removed $sevenZipDir"
    }

    # 6. Directories
    # Use cmd /c rd /s /q instead of Remove-Item -Recurse — PowerShell's Remove-Item hangs
    # on large directory trees (the Dynamics365 folder can contain GB of extracted metadata).
    Write-Log -Level INFO -Message '--- Removing created directories ---'
    $dirsToRemove = @(
        $config.paths.customMetadata,
        [System.Environment]::ExpandEnvironmentVariables($config.paths.dynamics365Assets),
        [System.Environment]::ExpandEnvironmentVariables($config.paths.stagingDir)
    )
    foreach ($dir in $dirsToRemove) {
        if (Test-Path $dir) {
            Write-Log -Level ACTION -Message "Removing: $dir"
            try {
                & cmd.exe /c "rd /s /q `"$dir`"" 2>&1 | Out-Null
                if (Test-Path $dir) {
                    # Fallback if rd didn't fully remove it (e.g. locked files)
                    Remove-Item -Path $dir -Recurse -Force -ErrorAction Stop
                }
                Write-Log -Level OK -Message "Removed: $dir"
            }
            catch { Write-Log -Level WARN -Message "Could not fully remove $dir`: $($_.Exception.Message)" }
        }
        else {
            Write-Log -Level SKIP -Message "Not found: $dir"
        }
    }

    # 7. Remove VS desktop shortcut
    Write-Log -Level INFO -Message '--- Removing VS 2022 desktop shortcut ---'
    $desktopPath = [System.Environment]::GetFolderPath('Desktop')
    $desktopShortcut = Join-Path $desktopPath 'Visual Studio 2022.lnk'
    if (Test-Path $desktopShortcut) {
        try {
            Remove-Item -Path $desktopShortcut -Force
            Write-Log -Level OK -Message 'Removed VS 2022 desktop shortcut'
        }
        catch { Write-Log -Level WARN -Message "Could not remove desktop shortcut: $($_.Exception.Message)" }
    }
    else {
        Write-Log -Level SKIP -Message 'No VS 2022 desktop shortcut found'
    }

    # 8. Remove breadcrumb
    Write-Log -Level INFO -Message '--- Removing breadcrumb ---'
    if (Test-Path $script:BreadcrumbDir) {
        try {
            Remove-Item -Path $script:BreadcrumbDir -Recurse -Force
            Write-Log -Level OK -Message 'Breadcrumb removed'
        }
        catch { Write-Log -Level WARN -Message "Could not remove breadcrumb: $($_.Exception.Message)" }
    }

    Write-Log -Level OK -Message '=== Reset complete. Machine is ready for a clean bootstrap run. ==='
    Complete-Logging
    exit 0
}

# ---------------------------------------------------------------------------
# Verify-only mode
# ---------------------------------------------------------------------------
if ($Verify) {
    Write-Log -Level INFO -Message 'Running in verify-only mode (post-validation checks only)...'

    # Need minimal inputs for validation
    $userInputs = @{
        CustomMetadataPath = if ($CustomMetadataPath) { $CustomMetadataPath } else { $config.paths.customMetadata }
        InstallSevenZip    = if ($InstallSevenZip) { $InstallSevenZip } else { 'Yes' }
    }

    $vsPath = Get-VSInstallPath
    $validationResults = Invoke-PostValidation -Config $config -UserInputs $userInputs -VSInstallPath $vsPath

    if ($validationResults.Passed) {
        Write-Log -Level OK -Message 'All post-validation checks passed'
    }
    else {
        Write-Log -Level WARN -Message 'Some checks did not pass. See details above.'
    }

    Complete-Logging
    exit $(if ($validationResults.Passed) { 0 } else { 1 })
}

# ===========================================================================
# PHASE 0: User Input Gathering
# ===========================================================================
$phaseNumber = 0
$phaseName = $phaseNames[$phaseNumber]
$phaseTimer = [System.Diagnostics.Stopwatch]::StartNew()

try {
    Write-PhaseStart -PhaseNumber $phaseNumber -PhaseName $phaseName

    $userInputs = Get-UserInputs -BoundParameters $PSBoundParameters -Defaults $config

    # Register secrets for masking
    if ($userInputs.ContainsKey('ClientSecret') -and $userInputs['ClientSecret']) {
        Register-Secret -Value $userInputs['ClientSecret']
    }

    # Save breadcrumb with resolved inputs (excludes secrets)
    Save-Breadcrumb -UserInputs $userInputs

    $phaseTimer.Stop()
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status OK -Elapsed $phaseTimer.Elapsed
    $phaseResults += @{
        PhaseNumber = $phaseNumber
        PhaseName   = $phaseName
        Status      = 'OK'
        Elapsed     = $phaseTimer.Elapsed
    }
}
catch {
    $phaseTimer.Stop()
    Write-Log -Level ERROR -Message "Phase $phaseNumber failed: $($_.Exception.Message)"
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
        -ErrorMessage $_.Exception.Message -ActionMessage 'Fix the issue and re-run the script'
    $phaseResults += @{
        PhaseNumber  = $phaseNumber
        PhaseName    = $phaseName
        Status       = 'FAILED'
        Elapsed      = $phaseTimer.Elapsed
        ErrorMessage = $_.Exception.Message
    }

    # Phase 0 is critical
    $scriptStopwatch.Stop()
    Write-ScriptFooter -PhaseResults $phaseResults -TotalElapsed $scriptStopwatch.Elapsed
    Complete-Logging
    exit 1
}

# ===========================================================================
# PHASE 1: Environment Provisioning (optional — only for CreateNew mode)
# ===========================================================================
$phaseNumber = 1
$phaseName = $phaseNames[$phaseNumber]
$phaseTimer = [System.Diagnostics.Stopwatch]::StartNew()

if ($userInputs['EnvironmentMode'] -eq 'CreateNew') {
    try {
        Write-PhaseStart -PhaseNumber $phaseNumber -PhaseName $phaseName

        $provisionResult = Invoke-PPEnvironmentProvisioning -Config $config -UserInputs $userInputs

        if ($provisionResult.Status -eq 'Succeeded') {
            $userInputs['DataverseUrl'] = $provisionResult.DataverseUrl
            # Normalize: ensure trailing slash
            if ($userInputs['DataverseUrl'] -and -not $userInputs['DataverseUrl'].EndsWith('/')) {
                $userInputs['DataverseUrl'] += '/'
            }
            Write-Log -Level OK -Message "Environment ready! Dataverse URL: $($userInputs['DataverseUrl'])"

            # Update breadcrumb with the new DataverseUrl
            Save-Breadcrumb -UserInputs $userInputs

            $phaseTimer.Stop()
            Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status OK -Elapsed $phaseTimer.Elapsed
            $phaseResults += @{
                PhaseNumber = $phaseNumber
                PhaseName   = $phaseName
                Status      = 'OK'
                Elapsed     = $phaseTimer.Elapsed
            }
        }
        elseif ($provisionResult.Status -eq 'Timeout') {
            $phaseTimer.Stop()
            Write-Log -Level WARN -Message "Provisioning timed out after $($provisionResult.ElapsedMinutes) minutes."
            Write-Log -Level INFO -Message "Environment ID: $($provisionResult.EnvironmentId)"
            Write-Host ''
            Write-Host '  The environment is still being provisioned.' -ForegroundColor Yellow
            Write-Host "  Environment ID: $($provisionResult.EnvironmentId)" -ForegroundColor Yellow
            Write-Host ''
            Write-Host '  Options:' -ForegroundColor Cyan
            Write-Host '    - Enter additional minutes to wait (e.g. 60)' -ForegroundColor White
            Write-Host '    - Press Enter to exit (you can re-run later with -DataverseUrl once ready)' -ForegroundColor White
            Write-Host ''
            $extendInput = Read-Host '  Additional minutes to wait (or Enter to exit)'

            if (-not [string]::IsNullOrWhiteSpace($extendInput)) {
                $extendMinutes = 0
                if ([int]::TryParse($extendInput, [ref]$extendMinutes) -and $extendMinutes -gt 0) {
                    Write-Log -Level ACTION -Message "Extending wait by $extendMinutes minutes..."
                    $phaseTimer = [System.Diagnostics.Stopwatch]::StartNew()
                    $extendArgs = @{
                        EnvironmentId       = $provisionResult.EnvironmentId
                        TimeoutMinutes      = $extendMinutes
                        PollIntervalSeconds = $config.powerPlatformEnvironment.pollIntervalSeconds
                    }
                    if ($provisionResult.OperationUrl) {
                        $extendArgs.OperationUrl = $provisionResult.OperationUrl
                    }
                    $extendResult = Wait-UDEEnvironment @extendArgs

                    if ($extendResult.Status -eq 'Succeeded') {
                        $userInputs['DataverseUrl'] = $extendResult.DataverseUrl
                        if ($userInputs['DataverseUrl'] -and -not $userInputs['DataverseUrl'].EndsWith('/')) {
                            $userInputs['DataverseUrl'] += '/'
                        }
                        Write-Log -Level OK -Message "Environment ready! Dataverse URL: $($userInputs['DataverseUrl'])"
                        Save-Breadcrumb -UserInputs $userInputs

                        $phaseTimer.Stop()
                        Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status OK -Elapsed $phaseTimer.Elapsed
                        $phaseResults += @{
                            PhaseNumber = $phaseNumber
                            PhaseName   = $phaseName
                            Status      = 'OK'
                            Elapsed     = $phaseTimer.Elapsed
                        }
                    }
                    else {
                        $phaseTimer.Stop()
                        Write-Log -Level WARN -Message 'Extended wait also timed out.'
                        Write-Log -Level INFO -Message "Environment ID: $($provisionResult.EnvironmentId)"
                        Write-Log -Level INFO -Message 'Check Power Platform admin center for status, then re-run with -DataverseUrl.'
                        Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
                            -ErrorMessage 'Provisioning timeout' -ActionMessage 'Check admin center, then re-run with -DataverseUrl once environment is ready'
                        $phaseResults += @{
                            PhaseNumber   = $phaseNumber
                            PhaseName     = $phaseName
                            Status        = 'FAILED'
                            Elapsed       = $phaseTimer.Elapsed
                            ErrorMessage  = 'Provisioning timeout (extended wait)'
                            ActionMessage = 'Check admin center, then re-run with -DataverseUrl once environment is ready'
                        }

                        $scriptStopwatch.Stop()
                        Write-ScriptFooter -PhaseResults $phaseResults -TotalElapsed $scriptStopwatch.Elapsed
                        Complete-Logging
                        exit 1
                    }
                }
                else {
                    Write-Log -Level WARN -Message 'Invalid input. Exiting.'
                    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
                        -ErrorMessage 'Provisioning timeout' -ActionMessage 'Re-run with -DataverseUrl once environment is ready'
                    $phaseResults += @{
                        PhaseNumber   = $phaseNumber
                        PhaseName     = $phaseName
                        Status        = 'FAILED'
                        Elapsed       = $phaseTimer.Elapsed
                        ErrorMessage  = 'Provisioning timeout'
                        ActionMessage = 'Re-run with -DataverseUrl once environment is ready'
                    }

                    $scriptStopwatch.Stop()
                    Write-ScriptFooter -PhaseResults $phaseResults -TotalElapsed $scriptStopwatch.Elapsed
                    Complete-Logging
                    exit 1
                }
            }
            else {
                # User chose to exit
                Write-Log -Level INFO -Message 'User chose to exit. Environment provisioning is still in progress.'
                Write-Log -Level INFO -Message "Environment ID: $($provisionResult.EnvironmentId)"
                Write-Log -Level INFO -Message 'Re-run the script with -DataverseUrl once the environment is ready.'
                Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
                    -ErrorMessage 'Provisioning timeout -- user exited' -ActionMessage 'Re-run with -DataverseUrl once environment is ready'
                $phaseResults += @{
                    PhaseNumber   = $phaseNumber
                    PhaseName     = $phaseName
                    Status        = 'FAILED'
                    Elapsed       = $phaseTimer.Elapsed
                    ErrorMessage  = 'Provisioning timeout -- user exited'
                    ActionMessage = 'Re-run with -DataverseUrl once environment is ready'
                }

                # Save environment ID to breadcrumb for future reference
                $userInputs['PendingEnvironmentId'] = $provisionResult.EnvironmentId
                Save-Breadcrumb -UserInputs $userInputs

                $scriptStopwatch.Stop()
                Write-ScriptFooter -PhaseResults $phaseResults -TotalElapsed $scriptStopwatch.Elapsed
                Complete-Logging
                exit 1
            }
        }
        else {
            throw "Unexpected provisioning result status: $($provisionResult.Status)"
        }
    }
    catch {
        $phaseTimer.Stop()
        Write-Log -Level ERROR -Message "Phase $phaseNumber failed: $($_.Exception.Message)"
        Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
            -ErrorMessage $_.Exception.Message -ActionMessage 'Fix the issue and re-run, or use -EnvironmentMode Existing with a known Dataverse URL'
        $phaseResults += @{
            PhaseNumber   = $phaseNumber
            PhaseName     = $phaseName
            Status        = 'FAILED'
            Elapsed       = $phaseTimer.Elapsed
            ErrorMessage  = $_.Exception.Message
            ActionMessage = 'Fix the issue and re-run, or use -EnvironmentMode Existing with a known Dataverse URL'
        }

        # Phase 1 (provisioning) is critical
        $scriptStopwatch.Stop()
        Write-ScriptFooter -PhaseResults $phaseResults -TotalElapsed $scriptStopwatch.Elapsed
        Complete-Logging
        exit 1
    }
}
else {
    # Existing mode — skip environment provisioning
    $phaseTimer.Stop()
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status SKIPPED -Elapsed $phaseTimer.Elapsed
    $phaseResults += @{
        PhaseNumber = $phaseNumber
        PhaseName   = $phaseName
        Status      = 'SKIPPED'
        Elapsed     = $phaseTimer.Elapsed
    }
}

# ===========================================================================
# PHASE 2: PAC CLI & Dataverse Connectivity (Fail-Fast)
# ===========================================================================
$phaseNumber = 2
$phaseName = $phaseNames[$phaseNumber]
$phaseTimer = [System.Diagnostics.Stopwatch]::StartNew()

try {
    Write-PhaseStart -PhaseNumber $phaseNumber -PhaseName $phaseName

    # Install .NET 10 SDK (required by PAC CLI)
    $dotnetResult = Install-DotNetSdk -Config $config -ProxyServer $userInputs['ProxyServer']

    # Install PAC CLI
    $pacResult = Install-PacCli -Config $config -ProxyServer $userInputs['ProxyServer']

    # Authenticate to Dataverse
    $connectArgs = @{
        DataverseUrl    = $userInputs['DataverseUrl']
        AuthMethod      = $userInputs['AuthMethod']
        AuthProfileName = $config.pacCli.authProfileName
    }
    if ($userInputs['AuthMethod'] -eq 'ServicePrincipal') {
        $connectArgs.AppId = $userInputs['AppId']
        $connectArgs.ClientSecret = $userInputs['ClientSecret']
        $connectArgs.TenantId = $userInputs['TenantId']
    }

    $orgInfo = Connect-Dataverse @connectArgs

    $phaseTimer.Stop()
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status OK -Elapsed $phaseTimer.Elapsed
    $phaseResults += @{
        PhaseNumber = $phaseNumber
        PhaseName   = $phaseName
        Status      = 'OK'
        Elapsed     = $phaseTimer.Elapsed
    }
}
catch {
    $phaseTimer.Stop()
    Write-Log -Level ERROR -Message "Phase $phaseNumber failed: $($_.Exception.Message)"
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
        -ErrorMessage $_.Exception.Message -ActionMessage 'Verify your Dataverse URL and credentials, then re-run'
    $phaseResults += @{
        PhaseNumber    = $phaseNumber
        PhaseName      = $phaseName
        Status         = 'FAILED'
        Elapsed        = $phaseTimer.Elapsed
        ErrorMessage   = $_.Exception.Message
        ActionMessage  = 'Verify your Dataverse URL and credentials, then re-run'
    }

    # Phase 2 is critical - fail fast
    $scriptStopwatch.Stop()
    Write-ScriptFooter -PhaseResults $phaseResults -TotalElapsed $scriptStopwatch.Elapsed
    Complete-Logging
    exit 1
}

# ===========================================================================
# PHASE 3: Pre-Flight Checks
# ===========================================================================
$phaseNumber = 3
$phaseName = $phaseNames[$phaseNumber]
$phaseTimer = [System.Diagnostics.Stopwatch]::StartNew()

try {
    Write-PhaseStart -PhaseNumber $phaseNumber -PhaseName $phaseName

    $preFlightResults = Invoke-PreFlightChecks -Config $config -UserInputs $userInputs

    if (-not $preFlightResults.Passed) {
        throw 'Pre-flight checks failed. See details above.'
    }

    $phaseTimer.Stop()
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status OK -Elapsed $phaseTimer.Elapsed
    $phaseResults += @{
        PhaseNumber = $phaseNumber
        PhaseName   = $phaseName
        Status      = 'OK'
        Elapsed     = $phaseTimer.Elapsed
    }
}
catch {
    $phaseTimer.Stop()
    Write-Log -Level ERROR -Message "Phase $phaseNumber failed: $($_.Exception.Message)"
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
        -ErrorMessage $_.Exception.Message -ActionMessage 'Fix the failing checks and re-run'
    $phaseResults += @{
        PhaseNumber    = $phaseNumber
        PhaseName      = $phaseName
        Status         = 'FAILED'
        Elapsed        = $phaseTimer.Elapsed
        ErrorMessage   = $_.Exception.Message
        ActionMessage  = 'Fix the failing checks and re-run'
    }

    $scriptStopwatch.Stop()
    Write-ScriptFooter -PhaseResults $phaseResults -TotalElapsed $scriptStopwatch.Elapsed
    Complete-Logging
    exit 1
}

# ===========================================================================
# PHASE 4: Download Assets
# ===========================================================================
$phaseNumber = 4
$phaseName = $phaseNames[$phaseNumber]
$phaseTimer = [System.Diagnostics.Stopwatch]::StartNew()

try {
    Write-PhaseStart -PhaseNumber $phaseNumber -PhaseName $phaseName

    $downloads = Start-AssetDownloads `
        -Config $config `
        -UserInputs $userInputs `
        -WingetAvailable $preFlightResults.WingetAvailable

    $phaseTimer.Stop()
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status OK -Elapsed $phaseTimer.Elapsed
    $phaseResults += @{
        PhaseNumber = $phaseNumber
        PhaseName   = $phaseName
        Status      = 'OK'
        Elapsed     = $phaseTimer.Elapsed
    }
}
catch {
    $phaseTimer.Stop()
    Write-Log -Level ERROR -Message "Phase $phaseNumber failed: $($_.Exception.Message)"
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
        -ErrorMessage $_.Exception.Message -ActionMessage 'Check network connectivity and re-run'
    $phaseResults += @{
        PhaseNumber    = $phaseNumber
        PhaseName      = $phaseName
        Status         = 'FAILED'
        Elapsed        = $phaseTimer.Elapsed
        ErrorMessage   = $_.Exception.Message
        ActionMessage  = 'Check network connectivity and re-run'
    }

    $scriptStopwatch.Stop()
    Write-ScriptFooter -PhaseResults $phaseResults -TotalElapsed $scriptStopwatch.Elapsed
    Complete-Logging
    exit 1
}

# ===========================================================================
# PHASE 5: Visual Studio Installation
# ===========================================================================
$phaseNumber = 5
$phaseName = $phaseNames[$phaseNumber]
$phaseTimer = [System.Diagnostics.Stopwatch]::StartNew()

try {
    Write-PhaseStart -PhaseNumber $phaseNumber -PhaseName $phaseName

    $existingVSPath = if ($preFlightResults.VSFound) { $preFlightResults.VSPath } else { $null }

    $vsResult = Install-VisualStudio `
        -Config $config `
        -UserInputs $userInputs `
        -BootstrapperPath $downloads.VSBootstrapper `
        -ExistingVSPath $existingVSPath

    $phaseTimer.Stop()
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status OK -Elapsed $phaseTimer.Elapsed
    $phaseResults += @{
        PhaseNumber = $phaseNumber
        PhaseName   = $phaseName
        Status      = 'OK'
        Elapsed     = $phaseTimer.Elapsed
    }
}
catch {
    $phaseTimer.Stop()
    Write-Log -Level ERROR -Message "Phase $phaseNumber failed: $($_.Exception.Message)"
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
        -ErrorMessage $_.Exception.Message -ActionMessage 'Check if another install is in progress'
    $phaseResults += @{
        PhaseNumber    = $phaseNumber
        PhaseName      = $phaseName
        Status         = 'FAILED'
        Elapsed        = $phaseTimer.Elapsed
        ErrorMessage   = $_.Exception.Message
        ActionMessage  = 'Check if another install is in progress'
    }

    # VS install failure is non-fatal for remaining phases if VS was already present
    if (-not $preFlightResults.VSFound) {
        $scriptStopwatch.Stop()
        Write-ScriptFooter -PhaseResults $phaseResults -TotalElapsed $scriptStopwatch.Elapsed
        Complete-Logging
        exit 1
    }
    else {
        Write-Log -Level WARN -Message 'Continuing with existing VS installation despite modify failure...'
        $vsResult = @{ InstallPath = $preFlightResults.VSPath; IsNew = $false; ExitCode = -1 }
    }
}

# Refresh PATH after VS install — VS adds tools like sqllocaldb.exe, vsixinstaller.exe, etc.
Write-Log -Level DEBUG -Message 'Refreshing PATH after Visual Studio installation...'
$env:PATH = [System.Environment]::GetEnvironmentVariable('PATH', 'Machine') + ';' + [System.Environment]::GetEnvironmentVariable('PATH', 'User')

# ===========================================================================
# PHASE 6: Power Platform Tools VSIX
# ===========================================================================
$phaseNumber = 6
$phaseName = $phaseNames[$phaseNumber]
$phaseTimer = [System.Diagnostics.Stopwatch]::StartNew()

try {
    Write-PhaseStart -PhaseNumber $phaseNumber -PhaseName $phaseName

    $vsInstallPath = $vsResult.InstallPath
    if (-not $vsInstallPath) {
        $vsInstallPath = Get-VSInstallPath -Edition $userInputs['VSEdition']
    }

    if (-not $vsInstallPath -or -not (Test-Path $vsInstallPath)) {
        throw "Cannot find Visual Studio installation path. Expected: $($userInputs['VSInstallPath'])"
    }

    $extensionResult = Install-VSExtensions `
        -Config $config `
        -VsixPath $downloads.PPToolsVsix `
        -VSInstallPath $vsInstallPath

    $phaseTimer.Stop()
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status OK -Elapsed $phaseTimer.Elapsed
    $phaseResults += @{
        PhaseNumber = $phaseNumber
        PhaseName   = $phaseName
        Status      = 'OK'
        Elapsed     = $phaseTimer.Elapsed
    }
}
catch {
    $phaseTimer.Stop()
    Write-Log -Level ERROR -Message "Phase $phaseNumber failed: $($_.Exception.Message)"
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
        -ErrorMessage $_.Exception.Message -ActionMessage 'Close VS and re-run, or install manually from VS Marketplace'
    $phaseResults += @{
        PhaseNumber    = $phaseNumber
        PhaseName      = $phaseName
        Status         = 'FAILED'
        Elapsed        = $phaseTimer.Elapsed
        ErrorMessage   = $_.Exception.Message
        ActionMessage  = 'Close VS and re-run, or install manually from VS Marketplace'
    }
    # Non-fatal: continue to remaining phases
    Write-Log -Level WARN -Message 'Continuing despite VSIX install failure...'
}

# ===========================================================================
# PHASE 7: SQL Server LocalDB
# ===========================================================================
$phaseNumber = 7
$phaseName = $phaseNames[$phaseNumber]
$phaseTimer = [System.Diagnostics.Stopwatch]::StartNew()

try {
    Write-PhaseStart -PhaseNumber $phaseNumber -PhaseName $phaseName

    $localDBResult = Initialize-LocalDB -Config $config -CrossRefDBServer $userInputs['CrossRefDBServer']

    $phaseTimer.Stop()
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status OK -Elapsed $phaseTimer.Elapsed
    $phaseResults += @{
        PhaseNumber = $phaseNumber
        PhaseName   = $phaseName
        Status      = 'OK'
        Elapsed     = $phaseTimer.Elapsed
    }
}
catch {
    $phaseTimer.Stop()
    Write-Log -Level ERROR -Message "Phase $phaseNumber failed: $($_.Exception.Message)"
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
        -ErrorMessage $_.Exception.Message -ActionMessage 'Ensure VS installed LocalDB correctly'
    $phaseResults += @{
        PhaseNumber    = $phaseNumber
        PhaseName      = $phaseName
        Status         = 'FAILED'
        Elapsed        = $phaseTimer.Elapsed
        ErrorMessage   = $_.Exception.Message
        ActionMessage  = 'Ensure VS installed LocalDB correctly'
    }
    # Non-fatal: continue
    Write-Log -Level WARN -Message 'Continuing despite LocalDB setup failure...'
}

# ===========================================================================
# PHASE 8: Directory Setup & Environment Prep
# ===========================================================================
$phaseNumber = 8
$phaseName = $phaseNames[$phaseNumber]
$phaseTimer = [System.Diagnostics.Stopwatch]::StartNew()

try {
    Write-PhaseStart -PhaseNumber $phaseNumber -PhaseName $phaseName

    $envResult = Initialize-Environment `
        -Config $config `
        -UserInputs $userInputs `
        -WingetAvailable $preFlightResults.WingetAvailable `
        -SevenZipInstallerPath $downloads.SevenZipInstaller

    $phaseTimer.Stop()
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status OK -Elapsed $phaseTimer.Elapsed
    $phaseResults += @{
        PhaseNumber = $phaseNumber
        PhaseName   = $phaseName
        Status      = 'OK'
        Elapsed     = $phaseTimer.Elapsed
    }
}
catch {
    $phaseTimer.Stop()
    Write-Log -Level ERROR -Message "Phase $phaseNumber failed: $($_.Exception.Message)"
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
        -ErrorMessage $_.Exception.Message
    $phaseResults += @{
        PhaseNumber    = $phaseNumber
        PhaseName      = $phaseName
        Status         = 'FAILED'
        Elapsed        = $phaseTimer.Elapsed
        ErrorMessage   = $_.Exception.Message
    }
    # Non-fatal: continue to validation
    Write-Log -Level WARN -Message 'Continuing despite environment prep failure...'
}

# ===========================================================================
# PHASE 9: Post-Setup Verification
# ===========================================================================
$phaseNumber = 9
$phaseName = $phaseNames[$phaseNumber]
$phaseTimer = [System.Diagnostics.Stopwatch]::StartNew()

try {
    Write-PhaseStart -PhaseNumber $phaseNumber -PhaseName $phaseName

    $vsPath = if ($vsResult) { $vsResult.InstallPath } else { Get-VSInstallPath }
    $validationResults = Invoke-PostValidation -Config $config -UserInputs $userInputs -VSInstallPath $vsPath

    $phaseTimer.Stop()

    $phaseStatus = if ($validationResults.Passed) { 'OK' } else { 'FAILED' }
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status $phaseStatus -Elapsed $phaseTimer.Elapsed
    $phaseResults += @{
        PhaseNumber = $phaseNumber
        PhaseName   = $phaseName
        Status      = $phaseStatus
        Elapsed     = $phaseTimer.Elapsed
    }
}
catch {
    $phaseTimer.Stop()
    Write-Log -Level ERROR -Message "Phase $phaseNumber failed: $($_.Exception.Message)"
    Write-PhaseEnd -PhaseNumber $phaseNumber -PhaseName $phaseName -Status FAILED -Elapsed $phaseTimer.Elapsed `
        -ErrorMessage $_.Exception.Message
    $phaseResults += @{
        PhaseNumber    = $phaseNumber
        PhaseName      = $phaseName
        Status         = 'FAILED'
        Elapsed        = $phaseTimer.Elapsed
        ErrorMessage   = $_.Exception.Message
    }
}

# ===========================================================================
# WRAP-UP
# ===========================================================================
$scriptStopwatch.Stop()

# Print the script footer summary FIRST (phase results table)
Write-ScriptFooter -PhaseResults $phaseResults -TotalElapsed $scriptStopwatch.Elapsed

# ---------------------------------------------------------------------------
# Interactive post-bootstrap questions
# ---------------------------------------------------------------------------
$vsInstallPathFinal = if ($vsResult) { $vsResult.InstallPath } else { Get-VSInstallPath -Edition $userInputs['VSEdition'] }
$devenvExe = if ($vsInstallPathFinal) { Join-Path $vsInstallPathFinal 'Common7\IDE\devenv.exe' } else { $null }
$launchVS = $false
$fnoDownloadResult = $null

if ($devenvExe -and (Test-Path $devenvExe)) {
    # --- Create desktop shortcut? ---
    Write-Host ''
    $desktopPath = [System.Environment]::GetFolderPath('Desktop')
    $desktopShortcut = Join-Path $desktopPath 'Visual Studio 2022.lnk'
    if (-not (Test-Path $desktopShortcut)) {
        Write-Host '  Would you like to create a desktop shortcut for Visual Studio 2022? (Y/n) ' -ForegroundColor Cyan -NoNewline
        $shortcutResponse = Read-Host
        if ($shortcutResponse -ne 'n' -and $shortcutResponse -ne 'N') {
            try {
                $wshell = New-Object -ComObject WScript.Shell
                $shortcut = $wshell.CreateShortcut($desktopShortcut)
                $shortcut.TargetPath = $devenvExe
                $shortcut.Description = 'Visual Studio 2022'
                $shortcut.WorkingDirectory = Split-Path $devenvExe
                $shortcut.Save()
                Write-Log -Level OK -Message 'Desktop shortcut created for Visual Studio 2022'
                Write-Host '  Tip: Right-click the desktop shortcut and select "Pin to taskbar" to add it there.' -ForegroundColor DarkGray
            }
            catch {
                Write-Log -Level WARN -Message "Could not create desktop shortcut: $($_.Exception.Message)"
            }
        }
    }
    else {
        Write-Log -Level SKIP -Message 'Desktop shortcut for Visual Studio 2022 already exists'
    }

    # --- F&O Asset Download automation ---
    $fnoDownloadResult = Start-FnOAssetDownload -DevenvExe $devenvExe -OrgInfo $orgInfo -UserInputs $userInputs

    # If F&O automation launched VS, no need for separate launch prompt
    if ($fnoDownloadResult.Status -eq 'Automated') {
        $launchVS = $true
    }
    else {
        # --- Launch VS? ---
        Write-Host ''
        Write-Host '  Would you like to launch Visual Studio 2022 now? (Y/n) ' -ForegroundColor Cyan -NoNewline
        $launchResponse = Read-Host
        if ($launchResponse -ne 'n' -and $launchResponse -ne 'N') {
            $launchVS = $true
        }
    }
}

# Print the "Next Steps" guide LAST so it's the final thing visible in the console
Write-NextStepsGuide -OrgInfo $orgInfo -UserInputs $userInputs -Config $config -PhaseResults $phaseResults -VSLaunching $launchVS -FnODownloadResult $fnoDownloadResult

# Launch VS with a prominent reminder if the user opted in (and F&O automation didn't already launch it)
if ($launchVS -and (-not $fnoDownloadResult -or $fnoDownloadResult.Status -ne 'Automated')) {
    Write-Host ''
    Write-Host '  ================================================================' -ForegroundColor Yellow
    Write-Host '  >>>  Visual Studio 2022 is launching...                      <<<' -ForegroundColor Yellow
    Write-Host '  >>>                                                          <<<' -ForegroundColor Yellow
    Write-Host '  >>>  YOUR FIRST STEPS IN VISUAL STUDIO:                      <<<' -ForegroundColor Yellow
    Write-Host '  >>>  1. Tools > Download Dynamics 365 FinOps Assets          <<<' -ForegroundColor Yellow
    Write-Host '  >>>  2. Auth type: Office 365                                <<<' -ForegroundColor Yellow
    Write-Host '  >>>  3. Check "Display list of available organizations"      <<<' -ForegroundColor Yellow
    Write-Host '  >>>  4. Log in, then select your environment                 <<<' -ForegroundColor Yellow
    Write-Host '  ================================================================' -ForegroundColor Yellow
    Write-Host ''

    Write-Log -Level ACTION -Message 'Launching Visual Studio 2022...'
    Start-Process -FilePath $devenvExe
    Write-Log -Level OK -Message 'Visual Studio 2022 launched'
}

Complete-Logging

# Exit with appropriate code
$failedPhases = $phaseResults | Where-Object { $_.Status -eq 'FAILED' }
if ($failedPhases) {
    exit 1
}
else {
    exit 0
}


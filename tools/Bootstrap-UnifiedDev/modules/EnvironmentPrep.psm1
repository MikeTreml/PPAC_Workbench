#Requires -Version 5.1
<#
.SYNOPSIS
    Directory structure creation and environment preparation module for UnifiedDevBootstrap.
.DESCRIPTION
    Creates the required directory structure for Unified Developer Experience and
    installs 7-Zip via winget or direct download fallback.
#>

function Initialize-Environment {
    <#
    .SYNOPSIS
        Creates directory structure and installs 7-Zip.
    .PARAMETER Config
        The loaded defaults.json configuration object.
    .PARAMETER UserInputs
        The resolved user inputs hashtable.
    .PARAMETER WingetAvailable
        Whether winget is available.
    .PARAMETER SevenZipInstallerPath
        Path to pre-downloaded 7-Zip installer (if winget unavailable).
    .OUTPUTS
        Hashtable with created directories and 7-Zip status.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [PSObject]$Config,

        [Parameter(Mandatory)]
        [hashtable]$UserInputs,

        [bool]$WingetAvailable = $false,
        [string]$SevenZipInstallerPath
    )

    $results = @{
        DirectoriesCreated = @()
        SevenZipStatus     = 'NotRequested'
    }

    # --- Create directory structure ---
    Write-Log -Level INFO -Message 'Creating directory structure...'

    $dirsToCreate = @(
        @{
            Path = $UserInputs['CustomMetadataPath']
            Name = 'Custom metadata (ModelStoreFolder)'
        },
        @{
            Path = [System.Environment]::ExpandEnvironmentVariables($Config.paths.dynamics365Assets)
            Name = 'Dynamics 365 assets'
        },
        @{
            Path = [System.Environment]::ExpandEnvironmentVariables($Config.paths.runtimeSymLinks)
            Name = 'RuntimeSymLinks'
        },
        @{
            Path = [System.Environment]::ExpandEnvironmentVariables($Config.paths.xppConfig)
            Name = 'XPPConfig'
        }
    )

    foreach ($dir in $dirsToCreate) {
        if (Test-Path $dir.Path) {
            Write-Log -Level SKIP -Message "$($dir.Name) directory already exists: $($dir.Path)"
        }
        else {
            try {
                New-Item -ItemType Directory -Path $dir.Path -Force | Out-Null
                Write-Log -Level OK -Message "Created $($dir.Name): $($dir.Path)"
                $results.DirectoriesCreated += $dir.Path
            }
            catch {
                Write-Log -Level ERROR -Message "Failed to create $($dir.Name): $($dir.Path)" -Detail $_.Exception.Message
                throw
            }
        }
    }

    # --- Install 7-Zip ---
    if ($UserInputs['InstallSevenZip'] -eq 'Yes') {
        $results.SevenZipStatus = Install-SevenZip `
            -Config $Config `
            -WingetAvailable $WingetAvailable `
            -InstallerPath $SevenZipInstallerPath
    }
    else {
        Write-Log -Level SKIP -Message '7-Zip installation skipped by user'
        $results.SevenZipStatus = 'Skipped'
    }

    Write-Log -Level OK -Message 'Environment preparation complete'
    return $results
}

function Install-SevenZip {
    <#
    .SYNOPSIS
        Installs 7-Zip via winget or direct download fallback.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [PSObject]$Config,

        [bool]$WingetAvailable,
        [string]$InstallerPath
    )

    $sevenZipPath = $Config.tools.sevenZip.installPath

    # Check if already installed
    if (Test-Path $sevenZipPath) {
        Write-Log -Level SKIP -Message "7-Zip already installed at $sevenZipPath"
        return 'AlreadyInstalled'
    }

    # Also check PATH
    $sevenZipCmd = Get-Command '7z' -ErrorAction SilentlyContinue
    if ($sevenZipCmd) {
        Write-Log -Level SKIP -Message "7-Zip found on PATH: $($sevenZipCmd.Source)"
        return 'AlreadyInstalled'
    }

    # Try winget first
    if ($WingetAvailable) {
        Write-Log -Level ACTION -Message "Installing 7-Zip via winget ($($Config.tools.sevenZip.wingetId))..."

        $result = Start-ProcessWithSpinner `
            -FilePath 'winget' `
            -ArgumentList @('install', '--id', $Config.tools.sevenZip.wingetId, '--accept-source-agreements', '--accept-package-agreements', '--silent') `
            -DisplayName '7-Zip (winget)'

        if ($result.ExitCode -eq 0) {
            Write-Log -Level OK -Message '7-Zip installed via winget'
            return 'InstalledViaWinget'
        }
        else {
            Write-Log -Level WARN -Message "winget install returned exit code $($result.ExitCode). Trying direct installer..."
        }
    }

    # Direct installer fallback
    if ($InstallerPath -and (Test-Path $InstallerPath)) {
        Write-Log -Level ACTION -Message 'Installing 7-Zip via direct installer...'

        $result = Start-ProcessWithSpinner `
            -FilePath $InstallerPath `
            -ArgumentList @('/S') `
            -DisplayName '7-Zip'

        if ($result.ExitCode -eq 0) {
            Write-Log -Level OK -Message '7-Zip installed via direct installer'
            return 'InstalledDirect'
        }
        else {
            Write-Log -Level WARN -Message "7-Zip installer returned exit code $($result.ExitCode)"
            return 'InstallFailed'
        }
    }
    else {
        Write-Log -Level WARN -Message '7-Zip installer not available and winget failed. 7-Zip will need to be installed manually.'
        return 'NotInstalled'
    }
}

Export-ModuleMember -Function @(
    'Initialize-Environment'
)

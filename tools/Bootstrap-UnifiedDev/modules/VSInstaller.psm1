#Requires -Version 5.1
<#
.SYNOPSIS
    Visual Studio 2022 installation module for UnifiedDevBootstrap.
.DESCRIPTION
    Installs or modifies Visual Studio 2022 with the required workloads and components
    for Unified Developer Experience (F&O on Power Platform).
#>

function Install-VisualStudio {
    <#
    .SYNOPSIS
        Installs VS 2022 if not present, or modifies existing install to add required components.
    .PARAMETER Config
        The loaded defaults.json configuration object.
    .PARAMETER UserInputs
        The resolved user inputs hashtable.
    .PARAMETER BootstrapperPath
        Path to the pre-downloaded VS bootstrapper exe.
    .PARAMETER ExistingVSPath
        Path to existing VS installation (from pre-flight checks), or $null.
    .OUTPUTS
        Hashtable with InstallPath, IsNew, ExitCode.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [PSObject]$Config,

        [Parameter(Mandatory)]
        [hashtable]$UserInputs,

        [Parameter(Mandatory)]
        [string]$BootstrapperPath,

        [string]$ExistingVSPath
    )

    # Build the component list
    $components = @()
    foreach ($wl in $Config.visualStudio.workloads) {
        $components += @('--add', $wl)
    }
    foreach ($comp in $Config.visualStudio.components) {
        $components += @('--add', $comp)
    }
    if ($UserInputs['InstallDGML'] -eq 'Yes') {
        foreach ($opt in $Config.visualStudio.optionalComponents) {
            $components += @('--add', $opt)
        }
    }

    if ($ExistingVSPath) {
        return Update-ExistingVS -Config $Config -ExistingVSPath $ExistingVSPath -BootstrapperPath $BootstrapperPath -Components $components
    }
    else {
        return Install-FreshVS -Config $Config -UserInputs $UserInputs -BootstrapperPath $BootstrapperPath -Components $components
    }
}

function Install-FreshVS {
    [CmdletBinding()]
    param(
        [PSObject]$Config,
        [hashtable]$UserInputs,
        [string]$BootstrapperPath,
        [string[]]$Components
    )

    $edition = $UserInputs['VSEdition']
    Write-Log -Level ACTION -Message "Installing Visual Studio 2022 $edition (fresh install)..."

    if ($edition -ne 'Community') {
        Write-Log -Level WARN -Message "$edition edition requires a valid license. Ensure your organization has the appropriate licensing."
    }

    # Build argument list
    $args = @('--passive', '--norestart', '--wait')
    $args += $Components
    $args += @('--includeRecommended')

    # Add install path if custom
    $defaultPath = "C:\Program Files\Microsoft Visual Studio\2022\$edition"
    if ($UserInputs['VSInstallPath'] -and $UserInputs['VSInstallPath'] -ne $defaultPath) {
        $args += @('--installPath', "`"$($UserInputs['VSInstallPath'])`"")
    }

    Write-Log -Level DEBUG -Message "Bootstrapper: $BootstrapperPath"
    Write-Log -Level DEBUG -Message "Arguments: $($args -join ' ')"

    $result = Start-ProcessWithSpinner `
        -FilePath $BootstrapperPath `
        -ArgumentList $args `
        -DisplayName "Visual Studio 2022 $edition"

    $exitCode = $result.ExitCode

    # VS installer exit codes:
    # 0 = success
    # 3010 = success, reboot required
    # 5007 = product already installed
    # Other = failure
    switch ($exitCode) {
        0 {
            Write-Log -Level OK -Message "Visual Studio 2022 $edition installed successfully ($(Format-Elapsed $result.Duration))"
        }
        3010 {
            Write-Log -Level OK -Message "Visual Studio 2022 $edition installed successfully (reboot required)"
            Write-Log -Level WARN -Message 'A reboot is recommended after script completion'
        }
        5007 {
            Write-Log -Level SKIP -Message "Visual Studio 2022 $edition is already installed"
        }
        default {
            throw "Visual Studio installation failed with exit code $exitCode. Check the VS installer log at %TEMP%\dd_setup_*.log"
        }
    }

    # Determine actual install path
    $installPath = Get-VSInstallPath -Edition $edition
    if (-not $installPath) {
        $installPath = $UserInputs['VSInstallPath']
        if (-not $installPath) {
            $installPath = $defaultPath
        }
    }

    return @{
        InstallPath = $installPath
        IsNew       = $true
        ExitCode    = $exitCode
        Duration    = $result.Duration
    }
}

function Update-ExistingVS {
    [CmdletBinding()]
    param(
        [PSObject]$Config,
        [string]$ExistingVSPath,
        [string]$BootstrapperPath,
        [string[]]$Components
    )

    Write-Log -Level INFO -Message "Existing Visual Studio found at: $ExistingVSPath"
    Write-Log -Level ACTION -Message 'Modifying existing installation to ensure required components are present...'

    # Use the bootstrapper with 'modify' — the bootstrapper handles both fresh install and modify.
    # vs_installer.exe is the UI launcher and doesn't support CLI modify reliably.
    $args = @('modify', '--installPath', "`"$ExistingVSPath`"", '--passive', '--norestart', '--wait')
    $args += $Components

    Write-Log -Level DEBUG -Message "Bootstrapper: $BootstrapperPath"
    Write-Log -Level DEBUG -Message "Arguments: $($args -join ' ')"

    $result = Start-ProcessWithSpinner `
        -FilePath $BootstrapperPath `
        -ArgumentList $args `
        -DisplayName 'Visual Studio component update'

    $exitCode = $result.ExitCode

    # VS bootstrapper exit codes:
    # 0 = success
    # 3010 = success, reboot required
    # 5007 = already installed / no changes needed
    switch ($exitCode) {
        0 {
            Write-Log -Level OK -Message "Visual Studio components updated ($(Format-Elapsed $result.Duration))"
        }
        3010 {
            Write-Log -Level OK -Message 'Visual Studio components updated (reboot required)'
            Write-Log -Level WARN -Message 'A reboot is recommended after script completion'
        }
        5007 {
            Write-Log -Level SKIP -Message 'All requested components are already present'
        }
        default {
            Write-Log -Level WARN -Message "VS modify returned exit code $exitCode. Check %TEMP%\dd_setup_*.log for details."
        }
    }

    return @{
        InstallPath = $ExistingVSPath
        IsNew       = $false
        ExitCode    = $exitCode
        Duration    = $result.Duration
    }
}

function Get-VSInstallPath {
    <#
    .SYNOPSIS
        Finds VS 2022 install path using vswhere, optionally filtering by edition.
    #>
    [CmdletBinding()]
    param(
        [string]$Edition
    )

    $vswherePaths = @(
        "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe",
        "${env:ProgramFiles}\Microsoft Visual Studio\Installer\vswhere.exe"
    )

    $vswhere = $null
    foreach ($p in $vswherePaths) {
        if (Test-Path $p) { $vswhere = $p; break }
    }

    if (-not $vswhere) { return $null }

    try {
        $args = @('-version', '[17.0,18.0)', '-property', 'installationPath', '-utf8')
        if ($Edition) {
            $productId = "Microsoft.VisualStudio.Product.$Edition"
            $args += @('-products', $productId)
        }

        $path = & $vswhere @args 2>&1 | Select-Object -First 1
        if ($path -and (Test-Path $path)) {
            return $path.Trim()
        }
    }
    catch {
        Write-Log -Level DEBUG -Message "vswhere query failed: $($_.Exception.Message)"
    }

    return $null
}

Export-ModuleMember -Function @(
    'Install-VisualStudio',
    'Get-VSInstallPath'
)

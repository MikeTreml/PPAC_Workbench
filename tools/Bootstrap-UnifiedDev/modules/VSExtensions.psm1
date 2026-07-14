#Requires -Version 5.1
<#
.SYNOPSIS
    Visual Studio extension installation module for UnifiedDevBootstrap.
.DESCRIPTION
    Installs the Power Platform Tools VSIX using VSIXInstaller.exe.
    Handles already-installed (exit code 1001) as success.
    Runs devenv /updateconfiguration after install so VS picks up the extension.
#>

function Install-VSExtensions {
    <#
    .SYNOPSIS
        Installs the Power Platform Tools VSIX into Visual Studio.
    .PARAMETER Config
        The loaded defaults.json configuration object.
    .PARAMETER VsixPath
        Path to the pre-downloaded VSIX file.
    .PARAMETER VSInstallPath
        Path to the Visual Studio installation.
    .OUTPUTS
        Hashtable with Status and ExitCode.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [PSObject]$Config,

        [Parameter(Mandatory)]
        [string]$VsixPath,

        [Parameter(Mandatory)]
        [string]$VSInstallPath
    )

    $extensionName = $Config.vsExtensions.powerPlatformTools.name

    # Check for running devenv.exe
    Write-Log -Level INFO -Message 'Checking for running Visual Studio instances...'
    $devenvProcesses = Get-Process -Name 'devenv' -ErrorAction SilentlyContinue

    if ($devenvProcesses) {
        Write-Log -Level WARN -Message "Visual Studio is running ($($devenvProcesses.Count) instance(s) detected)."
        Write-Log -Level WARN -Message 'VSIX installation requires VS to be closed.'

        # Prompt user
        Write-Host ''
        Write-Host '  Visual Studio must be closed to install extensions.' -ForegroundColor Yellow
        Write-Host '  Please close all Visual Studio windows and press Enter to continue,' -ForegroundColor Yellow
        Write-Host '  or type "skip" to skip extension installation.' -ForegroundColor Yellow
        $response = Read-Host '  '

        if ($response -eq 'skip') {
            Write-Log -Level SKIP -Message 'VSIX installation skipped by user (VS was running)'
            return @{
                Status   = 'SKIPPED'
                ExitCode = -1
            }
        }

        # Re-check
        $devenvProcesses = Get-Process -Name 'devenv' -ErrorAction SilentlyContinue
        if ($devenvProcesses) {
            Write-Log -Level ERROR -Message 'Visual Studio is still running. Cannot install VSIX.'
            throw 'Visual Studio must be closed before VSIX installation. Close VS and re-run the script.'
        }
    }

    # Locate VSIXInstaller.exe and devenv.exe
    $vsixInstaller = Join-Path $VSInstallPath 'Common7\IDE\VSIXInstaller.exe'
    $devenvPath = Join-Path $VSInstallPath 'Common7\IDE\devenv.exe'

    if (-not (Test-Path $vsixInstaller)) {
        # Try via vswhere
        $vswherePaths = @(
            "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe",
            "${env:ProgramFiles}\Microsoft Visual Studio\Installer\vswhere.exe"
        )

        foreach ($vswhere in $vswherePaths) {
            if (Test-Path $vswhere) {
                $vsPath = & $vswhere -latest -property installationPath 2>&1 | Select-Object -First 1
                if ($vsPath) {
                    $vsixInstaller = Join-Path $vsPath.Trim() 'Common7\IDE\VSIXInstaller.exe'
                    $devenvPath = Join-Path $vsPath.Trim() 'Common7\IDE\devenv.exe'
                    if (Test-Path $vsixInstaller) { break }
                }
            }
        }
    }

    if (-not (Test-Path $vsixInstaller)) {
        throw "VSIXInstaller.exe not found. Expected at: $(Join-Path $VSInstallPath 'Common7\IDE\VSIXInstaller.exe')"
    }

    Write-Log -Level DEBUG -Message "VSIXInstaller: $vsixInstaller"
    Write-Log -Level DEBUG -Message "VSIX file: $VsixPath"
    Write-Log -Level DEBUG -Message "devenv: $devenvPath"

    # Check if the REAL extension is installed by looking for its extension.vsixmanifest
    # The previous approach matched a built-in VS config directory (ConnectedServices\Configs\...\powerplatform)
    # which is NOT the actual extension. Look for the manifest file with the actual extension ID instead.
    $alreadyInstalled = $false
    $extensionId = $Config.vsExtensions.powerPlatformTools.marketplaceId

    # Check per-machine extensions directory
    $extensionsDir = Join-Path $VSInstallPath 'Common7\IDE\Extensions'
    if (Test-Path $extensionsDir) {
        $manifests = Get-ChildItem -Path $extensionsDir -Recurse -Filter 'extension.vsixmanifest' -File -ErrorAction SilentlyContinue
        foreach ($manifest in $manifests) {
            $content = Get-Content $manifest.FullName -Raw -ErrorAction SilentlyContinue
            if ($content -and ($content -match '74dabc45-79ee-405e-bd3b-1bdcce2176cd' -or $content -match 'PowerPlatformToolsVS2022')) {
                Write-Log -Level INFO -Message "Power Platform Tools extension manifest found at: $($manifest.DirectoryName)"
                $alreadyInstalled = $true
                break
            }
        }
    }

    # Also check per-user extensions directory
    if (-not $alreadyInstalled) {
        $userExtDir = Join-Path $env:LOCALAPPDATA 'Microsoft\VisualStudio'
        if (Test-Path $userExtDir) {
            $userManifests = Get-ChildItem -Path $userExtDir -Recurse -Filter 'extension.vsixmanifest' -File -ErrorAction SilentlyContinue
            foreach ($manifest in $userManifests) {
                $content = Get-Content $manifest.FullName -Raw -ErrorAction SilentlyContinue
                if ($content -and ($content -match '74dabc45-79ee-405e-bd3b-1bdcce2176cd' -or $content -match 'PowerPlatformToolsVS2022')) {
                    Write-Log -Level INFO -Message "Power Platform Tools extension manifest found (per-user) at: $($manifest.DirectoryName)"
                    $alreadyInstalled = $true
                    break
                }
            }
        }
    }

    if (-not $alreadyInstalled) {
        Write-Log -Level INFO -Message 'Power Platform Tools extension not detected. Will install.'
    }

    # Install the VSIX — do NOT use /admin, which installs per-machine and can cause
    # VS not to load the extension properly. Standard per-user install is more reliable.
    Write-Log -Level ACTION -Message "Installing $extensionName..."

    $result = Start-ProcessWithSpinner `
        -FilePath $vsixInstaller `
        -ArgumentList @('/quiet', "`"$VsixPath`"") `
        -DisplayName $extensionName

    $exitCode = $result.ExitCode

    # VSIX installer exit codes:
    # 0    = success
    # 1001 = already installed (same version)
    # 2003 = newer version already installed
    # Other = failure
    switch ($exitCode) {
        0 {
            Write-Log -Level OK -Message "$extensionName installed successfully ($(Format-Elapsed $result.Duration))"
        }
        1001 {
            Write-Log -Level INFO -Message "$extensionName same version already installed (exit code 1001)"
        }
        2003 {
            Write-Log -Level INFO -Message "VSIXInstaller returned 2003 (newer version). Retrying with /force..."
            # Exit code 2003 can be misleading — VS may have a built-in stub that registers as
            # "newer" but doesn't include the full extension functionality. Force-install to override.
            $forceResult = Start-ProcessWithSpinner `
                -FilePath $vsixInstaller `
                -ArgumentList @('/quiet', '/force', "`"$VsixPath`"") `
                -DisplayName "$extensionName (force)"

            $exitCode = $forceResult.ExitCode
            Write-Log -Level DEBUG -Message "VSIXInstaller /force exit code: $exitCode"

            if ($exitCode -eq 0) {
                Write-Log -Level OK -Message "$extensionName force-installed successfully"
            }
            elseif ($exitCode -eq 1001) {
                Write-Log -Level OK -Message "$extensionName confirmed installed (exit code 1001 after force)"
            }
            else {
                Write-Log -Level WARN -Message "VSIXInstaller /force returned exit code $exitCode. Extension may need manual installation from VS Marketplace."
            }
        }
        default {
            if ($alreadyInstalled) {
                Write-Log -Level WARN -Message "VSIX installer returned code $exitCode, but extension manifest was found. Continuing."
            }
            else {
                throw "VSIX installation failed with exit code $exitCode. Check the VSIX installer log in %TEMP%."
            }
        }
    }

    # Run devenv /updateconfiguration to ensure VS picks up the newly installed extension.
    # Without this, VS may not detect the extension until the user manually triggers a refresh.
    if (Test-Path $devenvPath) {
        Write-Log -Level ACTION -Message 'Running devenv /updateconfiguration to register extension with VS...'
        try {
            $updateResult = Start-ProcessWithSpinner `
                -FilePath $devenvPath `
                -ArgumentList @('/updateconfiguration') `
                -DisplayName 'VS configuration update'
            Write-Log -Level DEBUG -Message "devenv /updateconfiguration exit code: $($updateResult.ExitCode)"
            if ($updateResult.ExitCode -eq 0) {
                Write-Log -Level OK -Message 'VS configuration updated — extension should appear on next launch'
            }
            else {
                Write-Log -Level WARN -Message "devenv /updateconfiguration returned exit code $($updateResult.ExitCode)"
            }
        }
        catch {
            Write-Log -Level WARN -Message "devenv /updateconfiguration failed: $($_.Exception.Message)"
        }
    }
    else {
        Write-Log -Level WARN -Message "devenv.exe not found at $devenvPath. Cannot update VS configuration."
    }

    return @{
        Status   = 'INSTALLED'
        ExitCode = $exitCode
    }
}

Export-ModuleMember -Function @(
    'Install-VSExtensions'
)

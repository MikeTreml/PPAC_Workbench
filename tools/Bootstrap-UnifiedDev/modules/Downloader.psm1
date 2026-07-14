#Requires -Version 5.1
<#
.SYNOPSIS
    Asset download module for UnifiedDevBootstrap.
.DESCRIPTION
    Downloads all installers and VSIX files to a staging directory before any installs begin.
    Validates all files after download.
#>

function Start-AssetDownloads {
    <#
    .SYNOPSIS
        Downloads VS bootstrapper, Power Platform Tools VSIX, and optionally 7-Zip to staging.
    .PARAMETER Config
        The loaded defaults.json configuration object.
    .PARAMETER UserInputs
        The resolved user inputs hashtable.
    .PARAMETER WingetAvailable
        Whether winget is available (affects 7-Zip download).
    .OUTPUTS
        Hashtable with paths to all downloaded files.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [PSObject]$Config,

        [Parameter(Mandatory)]
        [hashtable]$UserInputs,

        [bool]$WingetAvailable = $false
    )

    $stagingDir = [System.Environment]::ExpandEnvironmentVariables($Config.paths.stagingDir)
    if (-not (Test-Path $stagingDir)) {
        New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null
        Write-Log -Level INFO -Message "Created staging directory: $stagingDir"
    }
    else {
        Write-Log -Level INFO -Message "Using existing staging directory: $stagingDir"
    }

    $downloads = @{
        StagingDir       = $stagingDir
        VSBootstrapper   = $null
        PPToolsVsix      = $null
        SevenZipInstaller = $null
    }

    $proxyServer = $UserInputs['ProxyServer']

    # Configure proxy if specified
    if (-not [string]::IsNullOrWhiteSpace($proxyServer)) {
        Write-Log -Level INFO -Message "Configuring proxy: $proxyServer"
        [System.Net.WebRequest]::DefaultWebProxy = New-Object System.Net.WebProxy($proxyServer)
        [System.Net.WebRequest]::DefaultWebProxy.Credentials = [System.Net.CredentialCache]::DefaultNetworkCredentials
    }

    # --- VS 2022 Bootstrapper ---
    $vsEdition = $UserInputs['VSEdition']
    $bootstrapperUrl = $Config.visualStudio.bootstrapperUrls.$vsEdition
    if (-not $bootstrapperUrl) {
        throw "No bootstrapper URL found for VS edition '$vsEdition'"
    }
    $bootstrapperFile = "vs_$($vsEdition.ToLower()).exe"
    $bootstrapperPath = Join-Path $stagingDir $bootstrapperFile

    if (Test-Path $bootstrapperPath) {
        $fileSize = (Get-Item $bootstrapperPath).Length
        if ($fileSize -gt 0) {
            $fileSizeKB = [math]::Round($fileSize / 1KB, 0)
            Write-Log -Level SKIP -Message "VS bootstrapper already downloaded: $bootstrapperFile ($fileSizeKB KB)"
            $downloads.VSBootstrapper = $bootstrapperPath
        }
        else {
            Remove-Item $bootstrapperPath -Force
        }
    }

    if (-not $downloads.VSBootstrapper) {
        Start-FileDownload `
            -Url $bootstrapperUrl `
            -Destination $bootstrapperPath `
            -DisplayName "VS 2022 $vsEdition bootstrapper" `
            -ProxyServer $proxyServer
        $downloads.VSBootstrapper = $bootstrapperPath
    }

    # --- Power Platform Tools VSIX ---
    $ppToolsConfig = $Config.vsExtensions.powerPlatformTools
    $vsixPath = Join-Path $stagingDir $ppToolsConfig.fileName

    # Remove any stale VSIX from older runs that used the wrong filename/version
    $staleVsix = Join-Path $stagingDir 'PowerPlatformTools.vsix'
    if (($staleVsix -ne $vsixPath) -and (Test-Path $staleVsix)) {
        Remove-Item $staleVsix -Force -ErrorAction SilentlyContinue
        Write-Log -Level INFO -Message 'Removed stale PowerPlatformTools.vsix (wrong version from prior run)'
    }

    if (Test-Path $vsixPath) {
        $fileSize = (Get-Item $vsixPath).Length
        if ($fileSize -gt 0) {
            # Quick sanity check: a valid VS 2022 VSIX should be ~20 MB.
            # The VS 2019 version is a slightly different size. Re-download if suspiciously small.
            $oneMB = 1MB
            if ($fileSize -lt $oneMB) {
                $fileSizeKB = [math]::Round($fileSize / 1KB, 0)
                Write-Log -Level WARN -Message "Cached VSIX is only $fileSizeKB KB -- re-downloading"
                Remove-Item $vsixPath -Force
            }
            else {
                $fileSizeMB = [math]::Round($fileSize / 1MB, 1)
                Write-Log -Level SKIP -Message "Power Platform Tools VSIX already downloaded ($fileSizeMB MB)"
                $downloads.PPToolsVsix = $vsixPath
            }
        }
        else {
            Remove-Item $vsixPath -Force
        }
    }

    if (-not $downloads.PPToolsVsix) {
        Start-FileDownload `
            -Url $ppToolsConfig.downloadUrl `
            -Destination $vsixPath `
            -DisplayName $ppToolsConfig.name `
            -ProxyServer $proxyServer
        $downloads.PPToolsVsix = $vsixPath

        # Validate the downloaded VSIX targets VS 2022 (not VS 2019)
        try {
            Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction SilentlyContinue
            $zip = [System.IO.Compression.ZipFile]::OpenRead($vsixPath)
            $manifestEntry = $zip.Entries | Where-Object { $_.Name -eq 'extension.vsixmanifest' } | Select-Object -First 1
            if ($manifestEntry) {
                $stream = $manifestEntry.Open()
                $reader = New-Object System.IO.StreamReader($stream)
                $manifestContent = $reader.ReadToEnd()
                $reader.Close()
                $stream.Close()

                if ($manifestContent -match '\[16\.0,17\.0\)') {
                    Write-Log -Level ERROR -Message 'Downloaded VSIX targets VS 2019 [16.0,17.0) -- this is the WRONG version!'
                    Write-Log -Level ERROR -Message 'Expected VS 2022 [17.0,18.0). The marketplace API may be returning the wrong package.'
                    Write-Log -Level WARN -Message 'You can manually download the correct VSIX from VS Marketplace and place it in the staging folder.'
                }
                elseif ($manifestContent -match '\[17\.0,18\.0\)') {
                    Write-Log -Level OK -Message 'VSIX manifest confirmed: targets VS 2022 [17.0,18.0)'
                }
            }
            $zip.Dispose()
        }
        catch {
            Write-Log -Level DEBUG -Message "VSIX manifest check skipped: $($_.Exception.Message)"
        }
    }

    # --- 7-Zip (only if requested and winget not available) ---
    if ($UserInputs['InstallSevenZip'] -eq 'Yes') {
        $sevenZipPath = $Config.tools.sevenZip.installPath
        $sevenZipExists = Test-Path $sevenZipPath

        if ($sevenZipExists) {
            Write-Log -Level SKIP -Message "7-Zip already installed at $sevenZipPath"
        }
        elseif ($WingetAvailable) {
            Write-Log -Level INFO -Message '7-Zip will be installed via winget (no download needed)'
        }
        else {
            # Download 7-Zip installer
            $sevenZipInstaller = Join-Path $stagingDir '7z-installer.exe'

            if (Test-Path $sevenZipInstaller) {
                $fileSize = (Get-Item $sevenZipInstaller).Length
                if ($fileSize -gt 0) {
                    Write-Log -Level SKIP -Message "7-Zip installer already downloaded"
                    $downloads.SevenZipInstaller = $sevenZipInstaller
                }
                else {
                    Remove-Item $sevenZipInstaller -Force
                }
            }

            if (-not $downloads.SevenZipInstaller) {
                Start-FileDownload `
                    -Url $Config.tools.sevenZip.fallbackUrl `
                    -Destination $sevenZipInstaller `
                    -DisplayName '7-Zip installer' `
                    -ProxyServer $proxyServer
                $downloads.SevenZipInstaller = $sevenZipInstaller
            }
        }
    }
    else {
        Write-Log -Level SKIP -Message '7-Zip installation skipped by user'
    }

    # --- Validate all downloaded files ---
    Write-Log -Level INFO -Message 'Validating downloaded files...'
    $allValid = $true

    foreach ($key in @('VSBootstrapper', 'PPToolsVsix', 'SevenZipInstaller')) {
        $path = $downloads[$key]
        if ($path) {
            if (Test-Path $path) {
                $size = (Get-Item $path).Length
                if ($size -eq 0) {
                    Write-Log -Level ERROR -Message "Downloaded file is empty: $path"
                    $allValid = $false
                }
                else {
                    $sizeKB = [math]::Round($size / 1KB, 0)
                    Write-Log -Level OK -Message "Validated: $(Split-Path $path -Leaf) ($sizeKB KB)"
                }
            }
            else {
                Write-Log -Level ERROR -Message "Expected download not found: $path"
                $allValid = $false
            }
        }
    }

    if (-not $allValid) {
        throw 'One or more downloads failed validation. Check log for details.'
    }

    Write-Log -Level OK -Message 'All downloads completed and validated'
    return $downloads
}

Export-ModuleMember -Function @(
    'Start-AssetDownloads'
)

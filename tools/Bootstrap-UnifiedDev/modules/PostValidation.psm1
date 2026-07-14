#Requires -Version 5.1
<#
.SYNOPSIS
    Post-setup verification and health check module for UnifiedDevBootstrap.
.DESCRIPTION
    Runs comprehensive health checks after all installation phases complete.
    Validates PAC CLI, VS, extensions, LocalDB, 7-Zip, directories, and disk space.
#>

function Invoke-PostValidation {
    <#
    .SYNOPSIS
        Runs all health checks and returns pass/fail results.
    .PARAMETER Config
        The loaded defaults.json configuration object.
    .PARAMETER UserInputs
        The resolved user inputs hashtable.
    .PARAMETER VSInstallPath
        The Visual Studio installation path.
    .OUTPUTS
        Hashtable with check results and overall pass/fail.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [PSObject]$Config,

        [Parameter(Mandatory)]
        [hashtable]$UserInputs,

        [string]$VSInstallPath
    )

    $results = @{
        Passed = $true
        Checks = @()
    }

    Write-Log -Level INFO -Message 'Running post-setup verification...'

    # --- .NET SDK ---
    Write-Log -Level INFO -Message 'Verifying .NET SDK...'
    $dotnetCheck = Test-DotNetSdkInstalled -Config $Config
    $results.Checks += $dotnetCheck
    if ($dotnetCheck.Status -eq 'FAIL') { $results.Passed = $false }

    # --- PAC CLI installed and authenticated ---
    Write-Log -Level INFO -Message 'Verifying PAC CLI...'
    $pacCheck = Test-PacCli
    $results.Checks += $pacCheck
    if ($pacCheck.Status -eq 'FAIL') { $results.Passed = $false }

    # --- Visual Studio with correct components ---
    Write-Log -Level INFO -Message 'Verifying Visual Studio components...'
    $vsCheck = Test-VSComponents -Config $Config -VSInstallPath $VSInstallPath
    $results.Checks += $vsCheck
    if ($vsCheck.Status -eq 'FAIL') { $results.Passed = $false }

    # --- Power Platform Tools extension ---
    Write-Log -Level INFO -Message 'Verifying Power Platform Tools extension...'
    $ppCheck = Test-PPToolsExtension -VSInstallPath $VSInstallPath
    $results.Checks += $ppCheck
    if ($ppCheck.Status -eq 'FAIL') { $results.Passed = $false }

    # --- LocalDB ---
    Write-Log -Level INFO -Message 'Verifying LocalDB...'
    $dbCheck = Test-LocalDB -Config $Config
    $results.Checks += $dbCheck
    if ($dbCheck.Status -eq 'FAIL') { $results.Passed = $false }

    # --- 7-Zip ---
    if ($UserInputs['InstallSevenZip'] -eq 'Yes') {
        Write-Log -Level INFO -Message 'Verifying 7-Zip...'
        $zipCheck = Test-SevenZip -Config $Config
        $results.Checks += $zipCheck
        if ($zipCheck.Status -eq 'FAIL') { $results.Passed = $false }
    }

    # --- Directories ---
    Write-Log -Level INFO -Message 'Verifying directory structure...'
    $dirCheck = Test-Directories -Config $Config -UserInputs $UserInputs
    $results.Checks += $dirCheck
    if ($dirCheck.Status -eq 'FAIL') { $results.Passed = $false }

    # --- Disk Space ---
    Write-Log -Level INFO -Message 'Checking remaining disk space...'
    $diskCheck = Test-DiskSpace -Config $Config
    $results.Checks += $diskCheck
    if ($diskCheck.Status -eq 'FAIL') { $results.Passed = $false }

    # Summary
    $passCount = ($results.Checks | Where-Object { $_.Status -eq 'OK' }).Count
    $warnCount = ($results.Checks | Where-Object { $_.Status -eq 'WARN' }).Count
    $failCount = ($results.Checks | Where-Object { $_.Status -eq 'FAIL' }).Count
    $totalCount = $results.Checks.Count

    if ($failCount -gt 0) {
        Write-Log -Level ERROR -Message "Post-validation: $passCount/$totalCount passed, $failCount failed, $warnCount warning(s)"
    }
    elseif ($warnCount -gt 0) {
        Write-Log -Level WARN -Message "Post-validation: $passCount/$totalCount passed, $warnCount warning(s)"
    }
    else {
        Write-Log -Level OK -Message "Post-validation: All $totalCount checks passed"
    }

    return $results
}

function Test-PacCli {
    [CmdletBinding()]
    param()

    if (-not (Test-PacCliReady)) {
        $pac = Get-Command 'pac' -ErrorAction SilentlyContinue
        if ($pac) {
            Write-Log -Level WARN -Message 'PAC CLI launcher found but tools not functional'
            return @{ Name = 'PAC CLI'; Status = 'WARN'; Detail = 'Launcher only' }
        }
        Write-Log -Level ERROR -Message 'PAC CLI not found on PATH'
        return @{ Name = 'PAC CLI'; Status = 'FAIL'; Detail = 'Not installed' }
    }

    $version = Get-PacVersion

    try {
        $orgOutput = & pac env who 2>&1
        $orgExitCode = $LASTEXITCODE

        if ($orgExitCode -eq 0) {
            Write-Log -Level OK -Message "PAC CLI: authenticated (v$version)"
            return @{ Name = 'PAC CLI'; Status = 'OK'; Detail = "Authenticated, v$version" }
        }
        else {
            Write-Log -Level WARN -Message "PAC CLI installed (v$version) but auth check returned exit code $orgExitCode"
            return @{ Name = 'PAC CLI'; Status = 'WARN'; Detail = "Installed but auth unclear" }
        }
    }
    catch {
        Write-Log -Level WARN -Message "PAC CLI installed (v$version) but auth check failed: $($_.Exception.Message)"
        return @{ Name = 'PAC CLI'; Status = 'WARN'; Detail = "Installed, auth check error" }
    }
}

function Test-VSComponents {
    [CmdletBinding()]
    param(
        [PSObject]$Config,
        [string]$VSInstallPath
    )

    $vswherePaths = @(
        "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe",
        "${env:ProgramFiles}\Microsoft Visual Studio\Installer\vswhere.exe"
    )

    $vswhere = $null
    foreach ($p in $vswherePaths) {
        if (Test-Path $p) { $vswhere = $p; break }
    }

    if (-not $vswhere) {
        Write-Log -Level WARN -Message 'vswhere not found. Cannot verify VS components.'
        return @{ Name = 'VS Components'; Status = 'WARN'; Detail = 'vswhere not available' }
    }

    # Check for all required workloads
    $missingWorkloads = @()
    foreach ($requiredWorkload in $Config.visualStudio.workloads) {
        try {
            $result = & $vswhere -version '[17.0,18.0)' -requires $requiredWorkload -property installationPath -utf8 2>&1
            if ($result -and (Test-Path ($result | Select-Object -First 1))) {
                Write-Log -Level OK -Message "VS 2022 with $requiredWorkload workload found"
            }
            else {
                Write-Log -Level WARN -Message "VS 2022 found but $requiredWorkload workload may be missing"
                $missingWorkloads += $requiredWorkload
            }
        }
        catch {
            Write-Log -Level WARN -Message "vswhere query for $requiredWorkload failed: $($_.Exception.Message)"
            $missingWorkloads += $requiredWorkload
        }
    }

    if ($missingWorkloads.Count -eq 0) {
        $workloadList = ($Config.visualStudio.workloads | ForEach-Object { $_.Split('.')[-1] }) -join ', '
        return @{ Name = 'VS Components'; Status = 'OK'; Detail = "All workloads present ($workloadList)" }
    }
    else {
        $missingList = ($missingWorkloads | ForEach-Object { $_.Split('.')[-1] }) -join ', '
        return @{ Name = 'VS Components'; Status = 'WARN'; Detail = "Missing workloads: $missingList" }
    }
}

function Test-PPToolsExtension {
    [CmdletBinding()]
    param(
        [string]$VSInstallPath
    )

    if (-not $VSInstallPath -or -not (Test-Path $VSInstallPath)) {
        # Try to find VS
        $vswherePaths = @(
            "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe",
            "${env:ProgramFiles}\Microsoft Visual Studio\Installer\vswhere.exe"
        )

        foreach ($vswhere in $vswherePaths) {
            if (Test-Path $vswhere) {
                $VSInstallPath = & $vswhere -latest -property installationPath -utf8 2>&1 | Select-Object -First 1
                if ($VSInstallPath) { $VSInstallPath = $VSInstallPath.Trim() }
                break
            }
        }
    }

    if (-not $VSInstallPath -or -not (Test-Path $VSInstallPath)) {
        Write-Log -Level WARN -Message 'Cannot locate VS installation to check extensions'
        return @{ Name = 'PP Tools Extension'; Status = 'WARN'; Detail = 'VS path unknown' }
    }

    # Search for the REAL extension by looking for its extension.vsixmanifest file
    # containing the actual extension ID. A simple directory name search for '*PowerPlatform*'
    # falsely matches built-in VS config dirs like ConnectedServices\Configs\...\powerplatform.
    $found = $false
    $foundPath = $null

    # Check per-machine extensions directory
    $extensionsDir = Join-Path $VSInstallPath 'Common7\IDE\Extensions'
    if (Test-Path $extensionsDir) {
        $manifests = Get-ChildItem -Path $extensionsDir -Recurse -Filter 'extension.vsixmanifest' -File -ErrorAction SilentlyContinue
        foreach ($manifest in $manifests) {
            $content = Get-Content $manifest.FullName -Raw -ErrorAction SilentlyContinue
            if ($content -and ($content -match '74dabc45-79ee-405e-bd3b-1bdcce2176cd' -or $content -match 'PowerPlatformToolsVS2022')) {
                $found = $true
                $foundPath = $manifest.DirectoryName
                break
            }
        }
    }

    # Also check per-user extensions directory
    if (-not $found) {
        $userExtDir = Join-Path $env:LOCALAPPDATA 'Microsoft\VisualStudio'
        if (Test-Path $userExtDir) {
            $userManifests = Get-ChildItem -Path $userExtDir -Recurse -Filter 'extension.vsixmanifest' -File -ErrorAction SilentlyContinue
            foreach ($manifest in $userManifests) {
                $content = Get-Content $manifest.FullName -Raw -ErrorAction SilentlyContinue
                if ($content -and ($content -match '74dabc45-79ee-405e-bd3b-1bdcce2176cd' -or $content -match 'PowerPlatformToolsVS2022')) {
                    $found = $true
                    $foundPath = $manifest.DirectoryName
                    break
                }
            }
        }
    }

    if ($found) {
        Write-Log -Level OK -Message "Power Platform Tools extension found: $foundPath"
        return @{ Name = 'PP Tools Extension'; Status = 'OK'; Detail = 'Installed' }
    }
    else {
        Write-Log -Level WARN -Message 'Power Platform Tools extension manifest not found in VS extension directories'
        return @{ Name = 'PP Tools Extension'; Status = 'WARN'; Detail = 'Not detected' }
    }
}

function Test-LocalDB {
    [CmdletBinding()]
    param(
        [PSObject]$Config
    )

    $instanceName = $Config.localDB.instanceName
    $sqlLocalDb = Get-Command 'sqllocaldb' -ErrorAction SilentlyContinue

    if (-not $sqlLocalDb) {
        Write-Log -Level WARN -Message 'sqllocaldb not on PATH'
        return @{ Name = 'LocalDB'; Status = 'WARN'; Detail = 'sqllocaldb not found' }
    }

    $infoOutput = & sqllocaldb info $instanceName 2>&1
    $infoText = $infoOutput | Out-String

    if ($infoText -match 'Running') {
        Write-Log -Level OK -Message "LocalDB instance '$instanceName' is running"
        return @{ Name = 'LocalDB'; Status = 'OK'; Detail = 'Running' }
    }
    elseif ($LASTEXITCODE -eq 0) {
        Write-Log -Level WARN -Message "LocalDB instance '$instanceName' exists but may not be running"
        return @{ Name = 'LocalDB'; Status = 'WARN'; Detail = 'Not running' }
    }
    else {
        Write-Log -Level WARN -Message "LocalDB instance '$instanceName' not found"
        return @{ Name = 'LocalDB'; Status = 'WARN'; Detail = 'Instance missing' }
    }
}

function Test-SevenZip {
    [CmdletBinding()]
    param(
        [PSObject]$Config
    )

    $sevenZipPath = $Config.tools.sevenZip.installPath

    if (Test-Path $sevenZipPath) {
        Write-Log -Level OK -Message "7-Zip found at $sevenZipPath"
        return @{ Name = '7-Zip'; Status = 'OK'; Detail = 'Installed' }
    }

    $sevenZipCmd = Get-Command '7z' -ErrorAction SilentlyContinue
    if ($sevenZipCmd) {
        Write-Log -Level OK -Message "7-Zip found on PATH: $($sevenZipCmd.Source)"
        return @{ Name = '7-Zip'; Status = 'OK'; Detail = 'On PATH' }
    }

    Write-Log -Level WARN -Message '7-Zip not found'
    return @{ Name = '7-Zip'; Status = 'WARN'; Detail = 'Not installed' }
}

function Test-Directories {
    [CmdletBinding()]
    param(
        [PSObject]$Config,
        [hashtable]$UserInputs
    )

    $allOk = $true
    $missing = @()

    $dirs = @(
        $UserInputs['CustomMetadataPath'],
        [System.Environment]::ExpandEnvironmentVariables($Config.paths.dynamics365Assets),
        [System.Environment]::ExpandEnvironmentVariables($Config.paths.runtimeSymLinks),
        [System.Environment]::ExpandEnvironmentVariables($Config.paths.xppConfig)
    )

    foreach ($dir in $dirs) {
        if (Test-Path $dir) {
            Write-Log -Level OK -Message "Directory exists: $dir"
        }
        else {
            Write-Log -Level WARN -Message "Directory missing: $dir"
            $allOk = $false
            $missing += $dir
        }
    }

    if ($allOk) {
        return @{ Name = 'Directories'; Status = 'OK'; Detail = 'All present' }
    }
    else {
        return @{ Name = 'Directories'; Status = 'WARN'; Detail = "$($missing.Count) missing" }
    }
}

function Test-DiskSpace {
    [CmdletBinding()]
    param(
        [PSObject]$Config
    )

    $systemDrive = $env:SystemDrive
    if (-not $systemDrive) { $systemDrive = 'C:' }

    $vol = Get-CimInstance -ClassName Win32_LogicalDisk -Filter "DeviceID='$systemDrive'" -ErrorAction SilentlyContinue
    $freeGB = if ($vol) { [math]::Round($vol.FreeSpace / 1GB, 1) } else { 0 }

    $recGB = $Config.diskSpace.recommendedGB

    if ($freeGB -lt $Config.diskSpace.minimumGB) {
        Write-Log -Level WARN -Message "Low disk space: $freeGB GB free (minimum: $($Config.diskSpace.minimumGB) GB)"
        return @{ Name = 'Disk Space'; Status = 'WARN'; Detail = "$freeGB GB free" }
    }
    elseif ($freeGB -lt $recGB) {
        Write-Log -Level WARN -Message "Disk space adequate but low: $freeGB GB free (recommended: $recGB GB for metadata)"
        return @{ Name = 'Disk Space'; Status = 'WARN'; Detail = "$freeGB GB free" }
    }
    else {
        Write-Log -Level OK -Message "$freeGB GB free on $systemDrive"
        return @{ Name = 'Disk Space'; Status = 'OK'; Detail = "$freeGB GB free" }
    }
}

function Test-DotNetSdkInstalled {
    [CmdletBinding()]
    param(
        [PSObject]$Config
    )

    $majorVersion = $Config.dotnetSdk.majorVersion
    $sdkCheck = Test-DotNetSdk -MajorVersion $majorVersion

    if ($sdkCheck.Installed) {
        Write-Log -Level OK -Message ".NET $majorVersion SDK installed (v$($sdkCheck.Version))"
        return @{ Name = ".NET $majorVersion SDK"; Status = 'OK'; Detail = "v$($sdkCheck.Version)" }
    }

    # Check if dotnet CLI exists at all
    $dotnet = Get-Command 'dotnet' -ErrorAction SilentlyContinue
    if ($dotnet) {
        Write-Log -Level WARN -Message "dotnet CLI found but .NET $majorVersion SDK not detected"
        return @{ Name = ".NET $majorVersion SDK"; Status = 'WARN'; Detail = "dotnet present but SDK $majorVersion missing" }
    }

    Write-Log -Level WARN -Message ".NET $majorVersion SDK not found"
    return @{ Name = ".NET $majorVersion SDK"; Status = 'WARN'; Detail = 'Not installed' }
}

Export-ModuleMember -Function @(
    'Invoke-PostValidation'
)

#Requires -Version 5.1
<#
.SYNOPSIS
    Pre-flight validation checks for UnifiedDevBootstrap.
.DESCRIPTION
    Validates OS version, admin rights, disk space, internet connectivity,
    execution policy, existing VS installation, and winget availability.
#>

function Invoke-PreFlightChecks {
    <#
    .SYNOPSIS
        Runs all pre-flight checks and returns a results object.
    .PARAMETER Config
        The loaded defaults.json configuration object.
    .PARAMETER UserInputs
        The resolved user inputs hashtable.
    .OUTPUTS
        Hashtable with check results and overall pass/fail.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [PSObject]$Config,

        [Parameter(Mandatory)]
        [hashtable]$UserInputs
    )

    $results = @{
        Passed  = $true
        Checks  = @()
        VSFound = $false
        VSPath  = $null
        VSVersion = $null
        WingetAvailable = $false
        DotNetAvailable = $false
    }

    # --- OS Version ---
    Write-Log -Level INFO -Message 'Checking OS version...'
    $osVersion = [System.Environment]::OSVersion.Version
    $osMajor = $osVersion.Major
    $osBuild = $osVersion.Build

    if ($osMajor -ge 10) {
        $osCaption = try {
            (Get-CimInstance -ClassName Win32_OperatingSystem -ErrorAction Stop).Caption
        } catch { "Windows $osMajor" }
        Write-Log -Level OK -Message "$osCaption (Build $osBuild) detected"
        $results.Checks += @{ Name = 'OS Version'; Status = 'OK'; Detail = "$osCaption Build $osBuild" }
    }
    else {
        Write-Log -Level ERROR -Message "Windows 10 or later required. Found: Windows $osMajor (Build $osBuild)"
        $results.Checks += @{ Name = 'OS Version'; Status = 'FAIL'; Detail = "Windows $osMajor" }
        $results.Passed = $false
    }

    # --- Admin Rights ---
    Write-Log -Level INFO -Message 'Checking administrator rights...'
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator
    )

    if ($isAdmin) {
        Write-Log -Level OK -Message 'Running as Administrator'
        $results.Checks += @{ Name = 'Admin Rights'; Status = 'OK'; Detail = 'Elevated' }
    }
    else {
        Write-Log -Level ERROR -Message 'This script must be run as Administrator. Right-click PowerShell > Run as Administrator.'
        $results.Checks += @{ Name = 'Admin Rights'; Status = 'FAIL'; Detail = 'Not elevated' }
        $results.Passed = $false
    }

    # --- Disk Space ---
    Write-Log -Level INFO -Message 'Checking disk space on system drive...'
    $systemDrive = $env:SystemDrive
    if (-not $systemDrive) { $systemDrive = 'C:' }
    $drive = Get-PSDrive -Name $systemDrive.TrimEnd(':') -ErrorAction SilentlyContinue
    $freeGB = if ($drive) {
        [math]::Round($drive.Free / 1GB, 1)
    }
    else {
        # Fallback via WMI
        $vol = Get-CimInstance -ClassName Win32_LogicalDisk -Filter "DeviceID='$systemDrive'" -ErrorAction SilentlyContinue
        if ($vol) { [math]::Round($vol.FreeSpace / 1GB, 1) } else { 0 }
    }

    $minGB = $Config.diskSpace.minimumGB
    $recGB = $Config.diskSpace.recommendedGB

    if ($freeGB -lt $minGB) {
        Write-Log -Level ERROR -Message "Insufficient disk space: $freeGB GB free (minimum: $minGB GB)"
        $results.Checks += @{ Name = 'Disk Space'; Status = 'FAIL'; Detail = "$freeGB GB free" }
        $results.Passed = $false
    }
    elseif ($freeGB -lt $recGB) {
        Write-Log -Level WARN -Message "Free disk space is $freeGB GB (recommended: $recGB GB). Metadata extraction requires significant space."
        $results.Checks += @{ Name = 'Disk Space'; Status = 'WARN'; Detail = "$freeGB GB free" }
    }
    else {
        Write-Log -Level OK -Message "$freeGB GB free on $systemDrive (minimum: $minGB GB, recommended: $recGB GB)"
        $results.Checks += @{ Name = 'Disk Space'; Status = 'OK'; Detail = "$freeGB GB free" }
    }

    # --- Internet Connectivity ---
    Write-Log -Level INFO -Message 'Checking internet connectivity...'
    $connectivityOk = $true
    foreach ($url in $Config.connectivityCheckUrls) {
        try {
            $response = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 10 -ErrorAction Stop
            Write-Log -Level OK -Message "Reachable: $url (HTTP $($response.StatusCode))"
        }
        catch {
            Write-Log -Level WARN -Message "Cannot reach: $url ($($_.Exception.Message))"
            $connectivityOk = $false
        }
    }

    if ($connectivityOk) {
        $results.Checks += @{ Name = 'Internet'; Status = 'OK'; Detail = 'All endpoints reachable' }
    }
    else {
        Write-Log -Level WARN -Message 'Some URLs are unreachable. Downloads may fail. Check network/proxy settings.'
        $results.Checks += @{ Name = 'Internet'; Status = 'WARN'; Detail = 'Some endpoints unreachable' }
    }

    # --- Execution Policy ---
    Write-Log -Level INFO -Message 'Checking PowerShell execution policy...'
    $execPolicy = Get-ExecutionPolicy -Scope CurrentUser
    $machinePolicy = Get-ExecutionPolicy -Scope LocalMachine

    if ($execPolicy -in @('Restricted', 'AllSigned') -and $machinePolicy -in @('Restricted', 'AllSigned')) {
        Write-Log -Level WARN -Message "Execution policy may prevent script execution (CurrentUser: $execPolicy, LocalMachine: $machinePolicy)"
        Write-Log -Level INFO -Message 'Consider: Set-ExecutionPolicy -ExecutionPolicy RemoteSigned -Scope CurrentUser'
        $results.Checks += @{ Name = 'Execution Policy'; Status = 'WARN'; Detail = "CurrentUser: $execPolicy" }
    }
    else {
        Write-Log -Level OK -Message "Execution policy: CurrentUser=$execPolicy, LocalMachine=$machinePolicy"
        $results.Checks += @{ Name = 'Execution Policy'; Status = 'OK'; Detail = "CurrentUser: $execPolicy" }
    }

    # --- Existing VS Installation ---
    Write-Log -Level INFO -Message 'Checking for existing Visual Studio installation...'
    $vsInfo = Find-VisualStudioInstallation

    if ($vsInfo) {
        Write-Log -Level INFO -Message "Found VS $($vsInfo.Version) $($vsInfo.Edition) at $($vsInfo.InstallPath)"
        $results.VSFound = $true
        $results.VSPath = $vsInfo.InstallPath
        $results.VSVersion = $vsInfo.Version
        $results.Checks += @{ Name = 'Existing VS'; Status = 'INFO'; Detail = "VS $($vsInfo.Version) $($vsInfo.Edition)" }
    }
    else {
        Write-Log -Level INFO -Message 'No existing Visual Studio 2022 installation found. Will install fresh.'
        $results.Checks += @{ Name = 'Existing VS'; Status = 'INFO'; Detail = 'Not found' }
    }

    # --- Winget Availability ---
    Write-Log -Level INFO -Message 'Checking winget availability...'
    $winget = Get-Command 'winget' -ErrorAction SilentlyContinue

    if ($winget) {
        $wingetVersion = try { (& winget --version 2>&1) } catch { 'unknown' }
        Write-Log -Level OK -Message "winget available ($wingetVersion)"
        $results.WingetAvailable = $true
        $results.Checks += @{ Name = 'Winget'; Status = 'OK'; Detail = "$wingetVersion" }
    }
    else {
        Write-Log -Level WARN -Message 'winget not available. Some tools will use direct download fallback.'
        $results.Checks += @{ Name = 'Winget'; Status = 'WARN'; Detail = 'Not found' }
    }

    # --- .NET SDK (informational — Phase 2 will install if missing) ---
    Write-Log -Level INFO -Message 'Checking .NET SDK availability...'
    $dotnet = Get-Command 'dotnet' -ErrorAction SilentlyContinue
    if ($dotnet) {
        $dotnetVersion = try { (& dotnet --version 2>&1) } catch { 'unknown' }
        Write-Log -Level OK -Message "dotnet CLI available ($dotnetVersion)"
        $results.DotNetAvailable = $true
        $results.Checks += @{ Name = '.NET SDK'; Status = 'OK'; Detail = "$dotnetVersion" }
    }
    else {
        Write-Log -Level INFO -Message '.NET SDK not found. Phase 2 will install .NET 10 SDK (required by PAC CLI).'
        $results.Checks += @{ Name = '.NET SDK'; Status = 'INFO'; Detail = 'Not found (will install in Phase 2)' }
    }

    # --- PAC CLI (verify Phase 1 result) ---
    Write-Log -Level INFO -Message 'Checking PAC CLI installation...'
    if (Test-PacCliReady) {
        $pacVersion = Get-PacVersion
        Write-Log -Level OK -Message "PAC CLI installed (v$pacVersion)"
        $results.Checks += @{ Name = 'PAC CLI'; Status = 'OK'; Detail = "v$pacVersion" }
    }
    else {
        $pac = Get-Command 'pac' -ErrorAction SilentlyContinue
        if ($pac) {
            Write-Log -Level WARN -Message 'PAC CLI launcher found but tools not installed. Run "pac install latest".'
            $results.Checks += @{ Name = 'PAC CLI'; Status = 'WARN'; Detail = 'Launcher only' }
        }
        else {
            Write-Log -Level WARN -Message 'PAC CLI not found on PATH'
            $results.Checks += @{ Name = 'PAC CLI'; Status = 'WARN'; Detail = 'Not on PATH' }
        }
    }

    # Summary
    $failCount = ($results.Checks | Where-Object { $_.Status -eq 'FAIL' }).Count
    $warnCount = ($results.Checks | Where-Object { $_.Status -eq 'WARN' }).Count

    if ($failCount -gt 0) {
        Write-Log -Level ERROR -Message "Pre-flight checks: $failCount FAILED, $warnCount warnings"
    }
    elseif ($warnCount -gt 0) {
        Write-Log -Level WARN -Message "Pre-flight checks passed with $warnCount warning(s)"
    }
    else {
        Write-Log -Level OK -Message 'All pre-flight checks passed'
    }

    return $results
}

function Find-VisualStudioInstallation {
    <#
    .SYNOPSIS
        Detects existing VS 2022 installations using vswhere.
    .OUTPUTS
        Hashtable with InstallPath, Version, Edition, or $null.
    #>
    [CmdletBinding()]
    param()

    # Try vswhere at the standard location
    $vswherePaths = @(
        "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe",
        "${env:ProgramFiles}\Microsoft Visual Studio\Installer\vswhere.exe"
    )

    $vswhere = $null
    foreach ($p in $vswherePaths) {
        if (Test-Path $p) {
            $vswhere = $p
            break
        }
    }

    if (-not $vswhere) {
        Write-Log -Level DEBUG -Message 'vswhere.exe not found at standard locations'
        return $null
    }

    try {
        $json = & $vswhere -version '[17.0,18.0)' -format json -utf8 2>&1
        if ($LASTEXITCODE -ne 0 -or -not $json) {
            return $null
        }

        $instances = $json | Out-String | ConvertFrom-Json
        if (-not $instances -or $instances.Count -eq 0) {
            return $null
        }

        $latest = $instances | Sort-Object -Property installationVersion -Descending | Select-Object -First 1

        # Determine edition from productId
        $edition = 'Unknown'
        if ($latest.productId -match 'Community') { $edition = 'Community' }
        elseif ($latest.productId -match 'Professional') { $edition = 'Professional' }
        elseif ($latest.productId -match 'Enterprise') { $edition = 'Enterprise' }

        return @{
            InstallPath = $latest.installationPath
            Version     = $latest.installationVersion
            Edition     = $edition
            ProductId   = $latest.productId
        }
    }
    catch {
        Write-Log -Level DEBUG -Message "vswhere query failed: $($_.Exception.Message)"
        return $null
    }
}

Export-ModuleMember -Function @(
    'Invoke-PreFlightChecks',
    'Find-VisualStudioInstallation'
)

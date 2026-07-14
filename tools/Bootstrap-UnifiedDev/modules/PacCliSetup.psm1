#Requires -Version 5.1
<#
.SYNOPSIS
    PAC CLI installation and Dataverse authentication module.
.DESCRIPTION
    Installs Power Apps CLI, authenticates to Dataverse, and validates connectivity.
    Primes the WAM session for downstream VS extension auth.
#>

function Test-DotNetSdk {
    <#
    .SYNOPSIS
        Checks whether a .NET SDK matching the required major version is installed.
    .PARAMETER MajorVersion
        The required major version (e.g. 10).
    .OUTPUTS
        Hashtable with Installed ($true/$false) and Version (string or $null).
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [int]$MajorVersion
    )

    $dotnet = Get-Command 'dotnet' -ErrorAction SilentlyContinue
    if (-not $dotnet) {
        return @{ Installed = $false; Version = $null }
    }

    try {
        $sdkLines = & dotnet --list-sdks 2>&1
        foreach ($line in $sdkLines) {
            if ($line -match '^(\d+)\.(\d+\.\d+)') {
                $sdkMajor = [int]$Matches[1]
                if ($sdkMajor -eq $MajorVersion) {
                    $fullVersion = "$($Matches[1]).$($Matches[2])"
                    return @{ Installed = $true; Version = $fullVersion }
                }
            }
        }
    }
    catch {
        Write-Log -Level DEBUG -Message "dotnet --list-sdks failed: $($_.Exception.Message)"
    }

    return @{ Installed = $false; Version = $null }
}

function Install-DotNetSdk {
    <#
    .SYNOPSIS
        Installs the .NET SDK required by PAC CLI. Tries winget first, then direct download fallback.
    .PARAMETER Config
        The loaded defaults.json configuration object.
    .PARAMETER ProxyServer
        Optional proxy server URL.
    .OUTPUTS
        Hashtable with InstallMethod and Version.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [PSObject]$Config,

        [string]$ProxyServer
    )

    $majorVersion = $Config.dotnetSdk.majorVersion

    # Check for existing installation
    $sdkCheck = Test-DotNetSdk -MajorVersion $majorVersion
    if ($sdkCheck.Installed) {
        Write-Log -Level SKIP -Message ".NET $majorVersion SDK already installed (v$($sdkCheck.Version))"
        return @{
            InstallMethod = 'Existing'
            Version       = $sdkCheck.Version
        }
    }

    Write-Log -Level INFO -Message ".NET $majorVersion SDK not found. Attempting installation..."

    # Try winget first
    $winget = Get-Command 'winget' -ErrorAction SilentlyContinue
    if ($winget) {
        Write-Log -Level ACTION -Message "Installing .NET $majorVersion SDK via winget ($($Config.dotnetSdk.wingetId))..."
        try {
            $result = Start-ProcessWithSpinner `
                -FilePath 'winget' `
                -ArgumentList @('install', '--id', $Config.dotnetSdk.wingetId, '--accept-source-agreements', '--accept-package-agreements', '--silent') `
                -DisplayName ".NET $majorVersion SDK (winget)"

            if ($result.ExitCode -eq 0) {
                # Refresh PATH
                $env:PATH = [System.Environment]::GetEnvironmentVariable('PATH', 'Machine') + ';' + [System.Environment]::GetEnvironmentVariable('PATH', 'User')

                $sdkCheck = Test-DotNetSdk -MajorVersion $majorVersion
                if ($sdkCheck.Installed) {
                    Write-Log -Level OK -Message ".NET $majorVersion SDK installed via winget (v$($sdkCheck.Version))"
                    return @{
                        InstallMethod = 'winget'
                        Version       = $sdkCheck.Version
                    }
                }
                else {
                    Write-Log -Level WARN -Message "winget reported success but .NET $majorVersion SDK not detected. Trying direct download..."
                }
            }
            else {
                Write-Log -Level WARN -Message "winget install returned exit code $($result.ExitCode). Trying direct download..."
            }
        }
        catch {
            Write-Log -Level WARN -Message "winget install failed: $($_.Exception.Message). Trying direct download..."
        }
    }
    else {
        Write-Log -Level INFO -Message 'winget not available. Using direct download fallback...'
    }

    # Direct download fallback
    $stagingDir = [System.Environment]::ExpandEnvironmentVariables($Config.paths.stagingDir)
    if (-not (Test-Path $stagingDir)) {
        New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null
    }
    $installerPath = Join-Path $stagingDir $Config.dotnetSdk.installerFileName

    Start-FileDownload -Url $Config.dotnetSdk.directDownloadUrl -Destination $installerPath -DisplayName ".NET $majorVersion SDK" -ProxyServer $ProxyServer

    Write-Log -Level ACTION -Message "Running .NET $majorVersion SDK installer..."
    $result = Start-ProcessWithSpinner `
        -FilePath $installerPath `
        -ArgumentList @('/install', '/quiet', '/norestart') `
        -DisplayName ".NET $majorVersion SDK (installer)"

    if ($result.ExitCode -ne 0 -and $result.ExitCode -ne 3010) {
        throw ".NET $majorVersion SDK installation failed with exit code $($result.ExitCode)"
    }

    # Refresh PATH
    $env:PATH = [System.Environment]::GetEnvironmentVariable('PATH', 'Machine') + ';' + [System.Environment]::GetEnvironmentVariable('PATH', 'User')

    # Validate
    $sdkCheck = Test-DotNetSdk -MajorVersion $majorVersion
    if (-not $sdkCheck.Installed) {
        throw ".NET $majorVersion SDK installer completed but SDK not detected on PATH. A reboot may be required."
    }

    Write-Log -Level OK -Message ".NET $majorVersion SDK installed via direct download (v$($sdkCheck.Version))"
    return @{
        InstallMethod = 'DirectDownload'
        Version       = $sdkCheck.Version
    }
}

function Get-PacVersion {
    <#
    .SYNOPSIS
        Returns a clean PAC CLI version string (e.g. "2.2.1"), or $null if not available.
        PAC CLI doesn't have a proper --version flag; we extract from the banner output.
    #>
    [CmdletBinding()]
    param()

    try {
        $output = (& pac help 2>&1) | Out-String
        # Banner line looks like: "Microsoft PowerPlatform CLI" or "Version: 2.2.1+g666525f ..."
        if ($output -match 'Version:\s*([\d]+\.[\d]+\.[\d]+[^\s]*)') {
            return $Matches[1]
        }
        # Fallback: look for any version-like pattern
        if ($output -match '(\d+\.\d+\.\d+)') {
            return $Matches[1]
        }
    }
    catch {
        # pac not functional
    }
    return $null
}

function Test-PacCliReady {
    <#
    .SYNOPSIS
        Returns $true if pac CLI is on PATH and actually functional (not just the launcher shell).
    #>
    [CmdletBinding()]
    param()

    $pac = Get-Command 'pac' -ErrorAction SilentlyContinue
    if (-not $pac) { return $false }

    $output = try { (& pac help 2>&1) | Out-String } catch { '' }

    # The launcher shell returns "No Microsoft.PowerApps.CLI has been installed" when tools aren't downloaded yet
    if ($output -match 'No Microsoft\.PowerApps\.CLI has been installed|not installed|Please run.*pac install') {
        return $false
    }
    # A real CLI outputs the version banner with a version number
    if ($output -match 'Version:\s*\d+\.\d+') {
        return $true
    }
    return $false
}

function Initialize-PacCliTools {
    <#
    .SYNOPSIS
        Ensures the actual PAC CLI tools are downloaded (runs 'pac install latest').
        The winget package only installs the launcher; tools must be fetched separately.
    #>
    [CmdletBinding()]
    param()

    Write-Log -Level ACTION -Message 'Downloading PAC CLI tools (pac install latest)...'
    $installOutput = & pac install latest 2>&1
    $installExitCode = $LASTEXITCODE
    Write-Log -Level DEBUG -Message ($installOutput | Out-String)

    if ($installExitCode -ne 0) {
        Write-Log -Level WARN -Message "pac install latest returned exit code $installExitCode"
    }

    # Verify it's now functional
    if (-not (Test-PacCliReady)) {
        throw 'PAC CLI tools failed to install. Run "pac install latest" manually and re-run this script.'
    }

    $version = Get-PacVersion
    Write-Log -Level OK -Message "PAC CLI tools ready (v$version)"
}

function Install-PacCli {
    <#
    .SYNOPSIS
        Installs PAC CLI if not already present. Updates if already installed.
    .PARAMETER Config
        The loaded defaults.json configuration object.
    .PARAMETER ProxyServer
        Optional proxy server URL.
    .OUTPUTS
        Hashtable with InstallMethod and Version.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [PSObject]$Config,

        [string]$ProxyServer
    )

    # Check for existing PAC CLI (fully functional, not just launcher)
    if (Test-PacCliReady) {
        $version = Get-PacVersion
        Write-Log -Level SKIP -Message "PAC CLI already installed (v$version)"

        # Update to latest
        Write-Log -Level ACTION -Message 'Updating PAC CLI to latest version...'
        try {
            $updateOutput = & pac install latest 2>&1
            Write-Log -Level OK -Message 'PAC CLI updated to latest'
            Write-Log -Level DEBUG -Message ($updateOutput | Out-String)
        }
        catch {
            Write-Log -Level WARN -Message "Could not update PAC CLI: $($_.Exception.Message)"
        }

        $newVersion = Get-PacVersion
        return @{
            InstallMethod = 'Existing'
            Version       = $newVersion
        }
    }

    # Check if launcher exists but tools aren't downloaded yet
    $pacCmd = Get-Command 'pac' -ErrorAction SilentlyContinue
    if ($pacCmd) {
        Write-Log -Level INFO -Message 'PAC CLI launcher found but tools not yet installed. Downloading tools...'
        Initialize-PacCliTools
        $version = Get-PacVersion
        return @{
            InstallMethod = 'Existing (tools downloaded)'
            Version       = $version
        }
    }

    # Try winget first
    Write-Log -Level INFO -Message 'PAC CLI not found. Attempting installation...'
    $winget = Get-Command 'winget' -ErrorAction SilentlyContinue

    if ($winget) {
        Write-Log -Level ACTION -Message "Installing PAC CLI via winget ($($Config.pacCli.wingetId))..."
        try {
            $result = Start-ProcessWithSpinner `
                -FilePath 'winget' `
                -ArgumentList @('install', '--id', $Config.pacCli.wingetId, '--accept-source-agreements', '--accept-package-agreements', '--silent') `
                -DisplayName 'PAC CLI (winget)'

            if ($result.ExitCode -eq 0) {
                # Refresh PATH so we can find the pac launcher
                $env:PATH = [System.Environment]::GetEnvironmentVariable('PATH', 'Machine') + ';' + [System.Environment]::GetEnvironmentVariable('PATH', 'User')

                # winget installs the launcher shell only; now download the actual CLI tools
                Write-Log -Level INFO -Message 'winget installed PAC CLI launcher. Now downloading CLI tools...'
                Initialize-PacCliTools

                $version = Get-PacVersion
                Write-Log -Level OK -Message "PAC CLI fully installed via winget (v$version)"
                return @{
                    InstallMethod = 'winget'
                    Version       = $version
                }
            }
            else {
                Write-Log -Level WARN -Message "winget install returned exit code $($result.ExitCode). Trying MSI fallback..."
            }
        }
        catch {
            Write-Log -Level WARN -Message "winget install failed: $($_.Exception.Message). Trying MSI fallback..."
        }
    }
    else {
        Write-Log -Level INFO -Message 'winget not available. Using MSI fallback...'
    }

    # MSI fallback
    $stagingDir = [System.Environment]::ExpandEnvironmentVariables($Config.paths.stagingDir)
    if (-not (Test-Path $stagingDir)) {
        New-Item -ItemType Directory -Path $stagingDir -Force | Out-Null
    }
    $msiPath = Join-Path $stagingDir 'PowerAppsCLI.msi'

    Start-FileDownload -Url $Config.pacCli.msiUrl -Destination $msiPath -DisplayName 'PAC CLI MSI' -ProxyServer $ProxyServer

    $result = Start-ProcessWithSpinner `
        -FilePath 'msiexec' `
        -ArgumentList @('/i', "`"$msiPath`"", '/quiet', '/norestart') `
        -DisplayName 'PAC CLI (MSI)'

    if ($result.ExitCode -ne 0) {
        throw "PAC CLI MSI installation failed with exit code $($result.ExitCode)"
    }

    # Refresh PATH
    $env:PATH = [System.Environment]::GetEnvironmentVariable('PATH', 'Machine') + ';' + [System.Environment]::GetEnvironmentVariable('PATH', 'User')

    # MSI may also need tools downloaded
    if (-not (Test-PacCliReady)) {
        Write-Log -Level INFO -Message 'MSI installed PAC CLI launcher. Now downloading CLI tools...'
        Initialize-PacCliTools
    }

    $version = Get-PacVersion
    Write-Log -Level OK -Message "PAC CLI installed via MSI (v$version)"
    return @{
        InstallMethod = 'MSI'
        Version       = $version
    }
}

function Connect-Dataverse {
    <#
    .SYNOPSIS
        Authenticates to Dataverse using the selected auth method and validates connectivity.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string]$DataverseUrl,

        [Parameter(Mandatory)]
        [string]$AuthMethod,

        [string]$AuthProfileName = 'BootstrapEnv',
        [string]$AppId,
        [string]$ClientSecret,
        [string]$TenantId
    )

    # Sanity check: ensure PAC CLI is actually functional before attempting auth
    if (-not (Test-PacCliReady)) {
        throw 'PAC CLI is not functional. Run "pac install latest" and re-run this script.'
    }

    Write-Log -Level ACTION -Message "Authenticating to $DataverseUrl via $AuthMethod..."

    # Build pac auth create arguments
    $authArgs = @('auth', 'create', '--name', $AuthProfileName, '--environment', $DataverseUrl)

    switch ($AuthMethod) {
        'DeviceCode' {
            $authArgs += '--deviceCode'
            Write-Log -Level INFO -Message 'Device code flow selected. A code will appear - enter it at https://microsoft.com/devicelogin'
        }
        'ServicePrincipal' {
            if (-not $AppId -or -not $ClientSecret -or -not $TenantId) {
                throw 'ServicePrincipal auth requires AppId, ClientSecret, and TenantId'
            }
            $authArgs += @('--applicationId', $AppId, '--clientSecret', $ClientSecret, '--tenant', $TenantId)
        }
        'Interactive' {
            Write-Log -Level INFO -Message 'Interactive auth selected. A browser window will open for sign-in.'
        }
    }

    # Run pac auth create — minimize console so browser auth window is visible
    $isInteractive = ($AuthMethod -eq 'Interactive')
    if ($isInteractive) { Suspend-ConsoleWindow }
    try {
        $authOutput = & pac @authArgs 2>&1
        $authExitCode = $LASTEXITCODE
        if ($isInteractive) { Restore-ConsoleWindow }

        Write-Log -Level DEBUG -Message "pac auth create exit code: $authExitCode"
        Write-Log -Level DEBUG -Message ($authOutput | Out-String)

        if ($authExitCode -ne 0) {
            $errorText = $authOutput | Out-String
            if ($errorText -match 'could not be resolved|not found|404') {
                throw "Could not resolve Dataverse environment at $DataverseUrl. Verify the URL in Power Platform Admin Center."
            }
            elseif ($errorText -match 'Unauthorized|401|authentication failed|invalid') {
                throw "Authentication failed. Ensure your account has System Administrator role on this environment."
            }
            else {
                throw "pac auth create failed (exit code $authExitCode): $errorText"
            }
        }
    }
    catch {
        if ($isInteractive) { Restore-ConsoleWindow }
        if ($_.Exception.Message -match 'Cannot reach|network|timeout|connection') {
            throw "Cannot reach $DataverseUrl. Check network/proxy settings."
        }
        throw
    }

    Write-Log -Level OK -Message 'Authentication successful'

    # Validate connectivity with pac env who
    Write-Log -Level INFO -Message 'Validating Dataverse connectivity...'
    $orgInfo = Get-PacOrgInfo

    Write-Log -Level OK -Message "Connected to: $($orgInfo['FriendlyName'])"
    Write-Log -Level OK -Message "Org URL: $($orgInfo['OrgUrl'])"
    Write-Log -Level OK -Message "User: $($orgInfo['UserEmail'])"
    Write-Log -Level OK -Message "Environment ID: $($orgInfo['EnvironmentId'])"

    # WAM session priming info
    Write-Log -Level INFO -Message 'Your Windows session now has cached credentials via WAM (Web Account Manager).'
    Write-Log -Level INFO -Message 'When Visual Studio prompts for Dataverse login later, your credentials'
    Write-Log -Level INFO -Message 'should be pre-populated - just confirm to proceed.'

    return $orgInfo
}

function Get-PacOrgInfo {
    <#
    .SYNOPSIS
        Runs pac env who --json and returns parsed org info.
    #>
    [CmdletBinding()]
    param()

    try {
        $rawOutput = & pac env who --json 2>&1
        $exitCode = $LASTEXITCODE

        if ($exitCode -ne 0) {
            throw "pac env who failed with exit code $exitCode`: $($rawOutput | Out-String)"
        }

        # pac env who --json may include non-JSON lines before the actual JSON
        $jsonText = ($rawOutput | Out-String).Trim()

        # Try to find the JSON object in the output
        $jsonStart = $jsonText.IndexOf('{')
        if ($jsonStart -ge 0) {
            $jsonText = $jsonText.Substring($jsonStart)
        }
        else {
            throw "pac env who did not return JSON. Output: $jsonText"
        }

        $orgInfo = $jsonText | ConvertFrom-Json

        return @{
            FriendlyName  = if ($orgInfo.FriendlyName) { $orgInfo.FriendlyName } else { $orgInfo.OrgFriendlyName }
            OrgUrl        = if ($orgInfo.OrgUrl) { $orgInfo.OrgUrl } else { $orgInfo.InstanceUrl }
            UserEmail     = if ($orgInfo.UserEmail) { $orgInfo.UserEmail } else { $orgInfo.ConnectedAs }
            EnvironmentId = if ($orgInfo.EnvironmentId) { $orgInfo.EnvironmentId } else { $orgInfo.OrgId }
            OrgId         = if ($orgInfo.OrgId) { $orgInfo.OrgId } else { $orgInfo.EnvironmentId }
            RawJson       = $orgInfo
        }
    }
    catch {
        Write-Log -Level ERROR -Message 'Failed to retrieve environment info from PAC CLI' -Detail $_.Exception.Message
        throw "Dataverse connectivity validation failed: $($_.Exception.Message)"
    }
}

function Reset-PacCli {
    <#
    .SYNOPSIS
        Removes PAC CLI auth profiles and uninstalls PAC CLI.
    #>
    [CmdletBinding()]
    param()

    # Clear auth profiles
    $pac = Get-Command 'pac' -ErrorAction SilentlyContinue
    if ($pac) {
        Write-Log -Level ACTION -Message 'Clearing PAC CLI auth profiles...'
        try {
            $authList = & pac auth list 2>&1
            Write-Log -Level DEBUG -Message ($authList | Out-String)
            & pac auth clear 2>&1 | Out-Null
            Write-Log -Level OK -Message 'PAC CLI auth profiles cleared'
        }
        catch {
            Write-Log -Level WARN -Message "Could not clear auth profiles: $($_.Exception.Message)"
        }
    }

    # Uninstall via winget
    $winget = Get-Command 'winget' -ErrorAction SilentlyContinue
    if ($winget) {
        Write-Log -Level ACTION -Message 'Uninstalling PAC CLI via winget...'
        $result = Start-ProcessWithSpinner `
            -FilePath 'winget' `
            -ArgumentList @('uninstall', '--id', 'Microsoft.PowerAppsCLI', '--silent') `
            -DisplayName 'PAC CLI uninstall'
        Write-Log -Level DEBUG -Message "winget uninstall exit code: $($result.ExitCode)"
    }

    # Remove PAC CLI directory
    $pacDir = [System.Environment]::ExpandEnvironmentVariables('%LOCALAPPDATA%\Microsoft\PowerAppsCli')
    if (Test-Path $pacDir) {
        Write-Log -Level ACTION -Message "Removing PAC CLI directory: $pacDir"
        Remove-Item -Path $pacDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Log -Level OK -Message 'PAC CLI directory removed'
    }

    # Refresh PATH
    $env:PATH = [System.Environment]::GetEnvironmentVariable('PATH', 'Machine') + ';' + [System.Environment]::GetEnvironmentVariable('PATH', 'User')

    Write-Log -Level OK -Message 'PAC CLI reset complete'
}

Export-ModuleMember -Function @(
    'Test-DotNetSdk',
    'Install-DotNetSdk',
    'Install-PacCli',
    'Connect-Dataverse',
    'Get-PacOrgInfo',
    'Get-PacVersion',
    'Test-PacCliReady',
    'Reset-PacCli'
)

#Requires -Version 5.1
<#
.SYNOPSIS
    SQL Server LocalDB setup and validation module for UnifiedDevBootstrap.
.DESCRIPTION
    Creates, starts, and validates the MSSQLLocalDB instance required for
    cross-reference database operations.
#>

function Initialize-LocalDB {
    <#
    .SYNOPSIS
        Ensures the LocalDB instance exists, is started, and is connectable.
    .PARAMETER Config
        The loaded defaults.json configuration object.
    .PARAMETER CrossRefDBServer
        The cross-reference DB server string (default: (LocalDB)\MSSQLLocalDB).
    .OUTPUTS
        Hashtable with Status and details.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [PSObject]$Config,

        [string]$CrossRefDBServer
    )

    $instanceName = $Config.localDB.instanceName
    if (-not $instanceName) { $instanceName = 'MSSQLLocalDB' }

    if (-not $CrossRefDBServer) {
        $CrossRefDBServer = $Config.localDB.connectionString
    }

    # Check if sqllocaldb is available
    Write-Log -Level INFO -Message 'Checking for SQL Server LocalDB...'
    $sqlLocalDb = Get-Command 'sqllocaldb' -ErrorAction SilentlyContinue

    if (-not $sqlLocalDb) {
        Write-Log -Level WARN -Message 'sqllocaldb.exe not found on PATH.'
        Write-Log -Level INFO -Message 'LocalDB is typically installed as part of Visual Studio.'
        Write-Log -Level INFO -Message 'If VS was just installed, it should be available. Checking common locations...'

        # Search common locations
        $commonPaths = @(
            "${env:ProgramFiles}\Microsoft SQL Server\*\Tools\Binn\SqlLocalDB.exe",
            "${env:ProgramFiles(x86)}\Microsoft SQL Server\*\Tools\Binn\SqlLocalDB.exe"
        )

        $sqlLocalDbPath = $null
        foreach ($pattern in $commonPaths) {
            $found = Get-ChildItem -Path $pattern -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
            if ($found) {
                $sqlLocalDbPath = $found.FullName
                break
            }
        }

        if ($sqlLocalDbPath) {
            Write-Log -Level INFO -Message "Found sqllocaldb at: $sqlLocalDbPath"
            $env:PATH += ";$(Split-Path $sqlLocalDbPath -Parent)"
        }
        else {
            Write-Log -Level ERROR -Message 'SQL Server LocalDB is not installed.'
            Write-Log -Level INFO -Message 'LocalDB is installed with Visual Studio. Ensure VS installation completed successfully.'
            throw 'sqllocaldb.exe not found. LocalDB must be installed (typically via Visual Studio).'
        }
    }

    # Check if instance exists
    Write-Log -Level INFO -Message "Checking for LocalDB instance '$instanceName'..."
    $instanceInfo = & sqllocaldb info $instanceName 2>&1
    $instanceExists = $LASTEXITCODE -eq 0

    if (-not $instanceExists) {
        # Create the instance
        Write-Log -Level ACTION -Message "Creating LocalDB instance '$instanceName'..."
        $createOutput = & sqllocaldb create $instanceName 2>&1
        $createExitCode = $LASTEXITCODE

        if ($createExitCode -ne 0) {
            Write-Log -Level DEBUG -Message ($createOutput | Out-String)
            throw "Failed to create LocalDB instance '$instanceName' (exit code $createExitCode)"
        }

        Write-Log -Level OK -Message "LocalDB instance '$instanceName' created"
    }
    else {
        Write-Log -Level SKIP -Message "LocalDB instance '$instanceName' already exists"
    }

    # Start the instance
    Write-Log -Level ACTION -Message "Starting LocalDB instance '$instanceName'..."
    $startOutput = & sqllocaldb start $instanceName 2>&1
    $startExitCode = $LASTEXITCODE

    if ($startExitCode -ne 0) {
        # May already be running
        $infoOutput = & sqllocaldb info $instanceName 2>&1
        $infoText = $infoOutput | Out-String
        if ($infoText -match 'Running') {
            Write-Log -Level SKIP -Message "LocalDB instance '$instanceName' is already running"
        }
        else {
            Write-Log -Level DEBUG -Message ($startOutput | Out-String)
            throw "Failed to start LocalDB instance '$instanceName' (exit code $startExitCode)"
        }
    }
    else {
        Write-Log -Level OK -Message "LocalDB instance '$instanceName' started"
    }

    # Show instance info
    $infoOutput = & sqllocaldb info $instanceName 2>&1
    Write-Log -Level DEBUG -Message "Instance info:`n$($infoOutput | Out-String)"

    # Validate connectivity
    Write-Log -Level INFO -Message "Validating connectivity to $CrossRefDBServer..."
    $sqlcmd = Get-Command 'sqlcmd' -ErrorAction SilentlyContinue

    if ($sqlcmd) {
        try {
            $versionOutput = & sqlcmd -S $CrossRefDBServer -Q "SELECT @@VERSION" -h -1 -W 2>&1
            $versionExitCode = $LASTEXITCODE

            if ($versionExitCode -eq 0) {
                $versionStr = ($versionOutput | Out-String).Trim()
                if ($versionStr) {
                    Write-Log -Level OK -Message 'LocalDB connectivity validated'
                    Write-Log -Level DEBUG -Message "SQL Server version: $($versionStr.Split("`n")[0])"
                }
            }
            else {
                Write-Log -Level WARN -Message "sqlcmd connection test returned exit code $versionExitCode"
                Write-Log -Level DEBUG -Message ($versionOutput | Out-String)
            }
        }
        catch {
            Write-Log -Level WARN -Message "sqlcmd connectivity test failed: $($_.Exception.Message)"
        }

        # List databases
        try {
            $dbOutput = & sqlcmd -S $CrossRefDBServer -Q "SELECT name FROM sys.databases" -h -1 -W 2>&1
            if ($LASTEXITCODE -eq 0) {
                Write-Log -Level DEBUG -Message "Databases: $(($dbOutput | Out-String).Trim())"
            }
        }
        catch {
            Write-Log -Level DEBUG -Message "Could not list databases: $($_.Exception.Message)"
        }
    }
    else {
        Write-Log -Level WARN -Message 'sqlcmd not found. Cannot validate LocalDB connectivity.'
        Write-Log -Level INFO -Message 'sqlcmd is typically installed with SQL Server tools or SSMS.'
    }

    return @{
        Status           = 'OK'
        InstanceName     = $instanceName
        ConnectionString = $CrossRefDBServer
    }
}

Export-ModuleMember -Function @(
    'Initialize-LocalDB'
)

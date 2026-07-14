#Requires -Version 5.1
<#
.SYNOPSIS
    Logging and diagnostic output module for UnifiedDevBootstrap.
.DESCRIPTION
    Provides timestamped, color-coded console output with simultaneous log file writing.
    All other modules depend on this module.
#>

# Module-scoped state
$script:LogFile = $null
$script:TranscriptFile = $null
$script:LogDir = 'C:\Temp'
$script:TotalPhases = 10
$script:SecretPatterns = @()

function Initialize-Logging {
    <#
    .SYNOPSIS
        Creates the log directory, sets log file paths, starts transcript, writes header banner.
    #>
    [CmdletBinding()]
    param(
        [string]$LogDirectory = 'C:\Temp',
        [int]$TotalPhases = 10
    )

    $script:LogDir = $LogDirectory
    $script:TotalPhases = $TotalPhases

    # Create log directory if needed
    if (-not (Test-Path $script:LogDir)) {
        New-Item -ItemType Directory -Path $script:LogDir -Force | Out-Null
    }

    $timestamp = Get-Date -Format 'yyyy-MM-dd_HHmmss'
    $script:LogFile = Join-Path $script:LogDir "UnifiedDevBootstrap-$timestamp.log"
    $script:TranscriptFile = Join-Path $script:LogDir "UnifiedDevBootstrap-$timestamp.transcript.txt"

    # Start PowerShell transcript for raw capture
    try {
        Start-Transcript -Path $script:TranscriptFile -Append -ErrorAction Stop | Out-Null
    }
    catch {
        # Transcript may already be running in some environments
        Write-Warning "Could not start transcript: $($_.Exception.Message)"
    }

    # Write system info header to log file
    $headerInfo = @(
        "UnifiedDevBootstrap Log"
        "Started: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
        "Host: $($env:COMPUTERNAME)"
        "OS: $([System.Environment]::OSVersion.VersionString)"
        "PowerShell: $($PSVersionTable.PSVersion)"
        ".NET: $([System.Runtime.InteropServices.RuntimeInformation]::FrameworkDescription)"
        "User: $($env:USERDOMAIN)\$($env:USERNAME)"
        "Admin: $(([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))"
        "Log file: $($script:LogFile)"
        "Transcript: $($script:TranscriptFile)"
        ""
    )
    $headerInfo | Out-File -FilePath $script:LogFile -Encoding UTF8

    # Console header banner
    $dateStr = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    $adminStr = if ($isAdmin) { 'Yes' } else { 'No' }
    $osCaption = try {
        (Get-CimInstance -ClassName Win32_OperatingSystem -ErrorAction Stop).Caption
    } catch {
        [System.Environment]::OSVersion.VersionString
    }
    $buildNumber = [System.Environment]::OSVersion.Version.Build

    $banner = @"

+=================================================================+
|          Unified Dev Experience Bootstrap Script                 |
|                                                                 |
|  Version:  1.0.0                                                |
|  Date:     $($dateStr.PadRight(51))|
|  Host:     $("$($env:COMPUTERNAME) ($osCaption $buildNumber)".PadRight(51))|
|  User:     $("$($env:USERDOMAIN)\$($env:USERNAME)".PadRight(51))|
|  Admin:    $($adminStr.PadRight(51))|
|  Log:      $($script:LogFile.PadRight(51))|
+=================================================================+
"@
    Write-Host $banner -ForegroundColor Cyan
    $banner | Out-File -FilePath $script:LogFile -Append -Encoding UTF8

    return @{
        LogFile        = $script:LogFile
        TranscriptFile = $script:TranscriptFile
    }
}

function Register-Secret {
    <#
    .SYNOPSIS
        Registers a string value to be masked in all log output.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string]$Value
    )

    if (-not [string]::IsNullOrWhiteSpace($Value)) {
        $script:SecretPatterns += [regex]::Escape($Value)
    }
}

function Mask-Secrets {
    <#
    .SYNOPSIS
        Replaces registered secret values with ******** in a string.
    #>
    [CmdletBinding()]
    param(
        [string]$Text
    )

    if (-not $Text -or $script:SecretPatterns.Count -eq 0) {
        return $Text
    }

    $result = $Text
    foreach ($pattern in $script:SecretPatterns) {
        $result = $result -replace $pattern, '********'
    }
    return $result
}

function Write-Log {
    <#
    .SYNOPSIS
        Writes a timestamped, color-coded message to both console and log file.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [ValidateSet('INFO', 'OK', 'WARN', 'ERROR', 'SKIP', 'ACTION', 'DEBUG')]
        [string]$Level,

        [Parameter(Mandatory)]
        [string]$Message,

        [string]$Detail
    )

    $timestamp = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'
    $maskedMessage = Mask-Secrets $Message
    $levelPadded = $Level.PadRight(6)
    $line = "[$timestamp] [$levelPadded] $maskedMessage"

    if ($Detail) {
        $maskedDetail = Mask-Secrets $Detail
        $line += "`n$(' ' * 22)$maskedDetail"
    }

    # Console color mapping
    $color = switch ($Level) {
        'INFO'   { 'White' }
        'OK'     { 'Green' }
        'WARN'   { 'Yellow' }
        'ERROR'  { 'Red' }
        'SKIP'   { 'Cyan' }
        'ACTION' { 'White' }
        'DEBUG'  { 'DarkGray' }
    }

    # Write to console
    if ($Level -eq 'ACTION') {
        Write-Host $line -ForegroundColor White
    }
    else {
        Write-Host $line -ForegroundColor $color
    }

    # Append to log file
    if ($script:LogFile) {
        $line | Out-File -FilePath $script:LogFile -Append -Encoding UTF8
    }
}

function Write-PhaseStart {
    <#
    .SYNOPSIS
        Writes a prominent phase-start banner with progress bar.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [int]$PhaseNumber,

        [Parameter(Mandatory)]
        [string]$PhaseName,

        [int]$TotalPhases = $script:TotalPhases
    )

    # Progress bar
    $completed = $PhaseNumber
    $barWidth = 20
    $filledCount = [math]::Floor(($completed / $TotalPhases) * $barWidth)
    $emptyCount = $barWidth - $filledCount
    $pct = [math]::Floor(($completed / $TotalPhases) * 100)
    $progressBar = ('=' * $filledCount) + ('-' * $emptyCount)

    $phaseTitle = "PHASE $PhaseNumber of $($TotalPhases): $PhaseName"

    $banner = @"

+==================================================================+
|  $($phaseTitle.PadRight(64))|
+==================================================================+
  Progress: [$progressBar] $pct%

"@

    Write-Host $banner -ForegroundColor Cyan

    if ($script:LogFile) {
        $banner | Out-File -FilePath $script:LogFile -Append -Encoding UTF8
    }
}

function Write-PhaseEnd {
    <#
    .SYNOPSIS
        Writes a phase-completion banner with status and elapsed time.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [int]$PhaseNumber,

        [Parameter(Mandatory)]
        [string]$PhaseName,

        [Parameter(Mandatory)]
        [ValidateSet('OK', 'FAILED', 'SKIPPED')]
        [string]$Status,

        [Parameter(Mandatory)]
        [timespan]$Elapsed,

        [string]$ErrorMessage,
        [string]$ActionMessage
    )

    $timeStr = Format-Elapsed $Elapsed
    $statusIcon = switch ($Status) {
        'OK'      { 'COMPLETE +' }
        'FAILED'  { 'FAILED x'   }
        'SKIPPED' { 'SKIPPED ~'  }
    }
    $statusColor = switch ($Status) {
        'OK'      { 'Green'  }
        'FAILED'  { 'Red'    }
        'SKIPPED' { 'Yellow' }
    }

    $headerLine = "  PHASE $PhaseNumber $statusIcon  (elapsed: $timeStr)"

    $lines = @()
    $lines += ''
    $lines += '+------------------------------------------------------------------+'
    $lines += "|$($headerLine.PadRight(66))|"

    if ($ErrorMessage) {
        $errLine = "  Error: $ErrorMessage"
        if ($errLine.Length -gt 66) { $errLine = $errLine.Substring(0, 63) + '...' }
        $lines += "|$($errLine.PadRight(66))|"
    }
    if ($ActionMessage) {
        $actLine = "  Action: $ActionMessage"
        if ($actLine.Length -gt 66) { $actLine = $actLine.Substring(0, 63) + '...' }
        $lines += "|$($actLine.PadRight(66))|"
    }
    if ($Status -eq 'FAILED' -and $script:LogFile) {
        $logLine = "  Log: $($script:LogFile)"
        if ($logLine.Length -gt 66) { $logLine = $logLine.Substring(0, 63) + '...' }
        $lines += "|$($logLine.PadRight(66))|"
    }

    $lines += '+------------------------------------------------------------------+'
    $lines += ''

    $bannerText = $lines -join "`n"
    Write-Host $bannerText -ForegroundColor $statusColor

    if ($script:LogFile) {
        $bannerText | Out-File -FilePath $script:LogFile -Append -Encoding UTF8
    }
}

function Write-ScriptFooter {
    <#
    .SYNOPSIS
        Writes the final summary table showing all phase results.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable[]]$PhaseResults,

        [Parameter(Mandatory)]
        [timespan]$TotalElapsed
    )

    $timeStr = Format-Elapsed $TotalElapsed

    # Determine if any phase failed
    $failedPhase = $PhaseResults | Where-Object { $_.Status -eq 'FAILED' } | Select-Object -First 1
    $completedCount = ($PhaseResults | Where-Object { $_.Status -eq 'OK' }).Count
    $totalCount = $script:TotalPhases

    if ($failedPhase) {
        $headerText = "BOOTSTRAP FAILED AT PHASE $($failedPhase.PhaseNumber)"
    }
    else {
        $headerText = 'BOOTSTRAP COMPLETE'
    }

    $lines = @()
    $lines += ''
    $lines += '+==================================================================+'
    $lines += "|  $($headerText.PadRight(64))|"
    $lines += '+==================================================================+'
    $lines += "|  Total elapsed: $($timeStr.PadRight(50))|"
    $lines += "|  Phases completed: $("$completedCount/$totalCount".PadRight(47))|"
    $lines += '|                                                                  |'

    # Phase summary rows
    $phaseNames = @(
        'User Inputs',
        'Environment Provisioning',
        'PAC CLI & Dataverse',
        'Pre-Flight Checks',
        'Downloads',
        'Visual Studio Install',
        'Power Platform Tools VSIX',
        'SQL Server LocalDB',
        'Directory Setup',
        'Post-Setup Verification'
    )

    for ($i = 0; $i -lt $totalCount; $i++) {
        $phaseResult = $PhaseResults | Where-Object { $_.PhaseNumber -eq $i } | Select-Object -First 1
        $pName = if ($i -lt $phaseNames.Count) { $phaseNames[$i] } else { "Phase $i" }
        $dots = '.' * [math]::Max(1, (30 - $pName.Length))

        if ($phaseResult) {
            $pTime = Format-Elapsed $phaseResult.Elapsed
            $statusStr = $phaseResult.Status.PadRight(7)
            $phaseLine = "  Phase $($i): $pName $dots $statusStr ($pTime)"
            $lines += "|$($phaseLine.PadRight(66))|"

            if ($phaseResult.Status -eq 'FAILED' -and $phaseResult.ErrorMessage) {
                $errLine = "    -- Error: $($phaseResult.ErrorMessage)"
                if ($errLine.Length -gt 66) { $errLine = $errLine.Substring(0, 63) + '...' }
                $lines += "|$($errLine.PadRight(66))|"
            }
            if ($phaseResult.ActionMessage) {
                $actLine = "    -- Action: $($phaseResult.ActionMessage)"
                if ($actLine.Length -gt 66) { $actLine = $actLine.Substring(0, 63) + '...' }
                $lines += "|$($actLine.PadRight(66))|"
            }
        }
        else {
            $phaseLine = "  Phase $($i): $pName $dots SKIPPED"
            $lines += "|$($phaseLine.PadRight(66))|"
        }
    }

    $lines += '|                                                                  |'
    if ($script:LogFile) {
        $logLine = "  Log saved: $($script:LogFile)"
        if ($logLine.Length -gt 66) { $logLine = $logLine.Substring(0, 63) + '...' }
        $lines += "|$($logLine.PadRight(66))|"
    }
    if ($failedPhase) {
        $lines += '|  Share this log file when requesting support.                   |'
    }
    $lines += '+==================================================================+'
    $lines += ''

    $footerText = $lines -join "`n"

    $color = if ($failedPhase) { 'Red' } else { 'Green' }
    Write-Host $footerText -ForegroundColor $color

    if ($script:LogFile) {
        $footerText | Out-File -FilePath $script:LogFile -Append -Encoding UTF8
    }
}

function Start-FileDownload {
    <#
    .SYNOPSIS
        Downloads a file with progress bar, hash logging, and proxy support.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string]$Url,

        [Parameter(Mandatory)]
        [string]$Destination,

        [Parameter(Mandatory)]
        [string]$DisplayName,

        [string]$ProxyServer
    )

    Write-Log -Level ACTION -Message "Downloading $DisplayName..."
    Write-Log -Level DEBUG -Message "URL: $Url"
    Write-Log -Level DEBUG -Message "Destination: $Destination"

    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()

    # Ensure destination directory exists
    $destDir = Split-Path $Destination -Parent
    if (-not (Test-Path $destDir)) {
        New-Item -ItemType Directory -Path $destDir -Force | Out-Null
    }

    try {
        $webClient = New-Object System.Net.WebClient

        if ($ProxyServer) {
            $webClient.Proxy = New-Object System.Net.WebProxy($ProxyServer)
            Write-Log -Level DEBUG -Message "Using proxy: $ProxyServer"
        }

        # Register progress event
        $progressData = @{ LastPct = -1 }
        $eventName = "Download_$(Get-Random)"
        $null = Register-ObjectEvent -InputObject $webClient -EventName DownloadProgressChanged -SourceIdentifier $eventName -Action {
            $pct = $EventArgs.ProgressPercentage
            $received = [math]::Round($EventArgs.BytesReceived / 1MB, 1)
            $total = [math]::Round($EventArgs.TotalBytesToReceive / 1MB, 1)
            if ($total -gt 0) {
                Write-Progress -Activity "Downloading $($Event.MessageData)" `
                    -Status "$received MB / $total MB" `
                    -PercentComplete $pct
            }
        } -MessageData $DisplayName

        $webClient.DownloadFile($Url, $Destination)

        $stopwatch.Stop()
        Write-Progress -Activity "Downloading $DisplayName" -Completed

        if (Test-Path $Destination) {
            $fileInfo = Get-Item $Destination
            $sizeMB = [math]::Round($fileInfo.Length / 1MB, 1)
            $elapsed = $stopwatch.Elapsed

            Write-Log -Level OK -Message "Downloaded $DisplayName ($sizeMB MB in $($elapsed.TotalSeconds.ToString('F1'))s)"

            # Log SHA256 hash
            try {
                $hash = (Get-FileHash -Path $Destination -Algorithm SHA256).Hash
                Write-Log -Level DEBUG -Message "SHA256: $hash"
            }
            catch {
                Write-Log -Level DEBUG -Message "Could not compute hash: $($_.Exception.Message)"
            }
        }
        else {
            throw "Download completed but file not found at $Destination"
        }
    }
    catch {
        $stopwatch.Stop()
        Write-Log -Level ERROR -Message "Failed to download $DisplayName" -Detail $_.Exception.Message
        throw
    }
    finally {
        Unregister-Event -SourceIdentifier $eventName -ErrorAction SilentlyContinue
        Remove-Job -Name $eventName -Force -ErrorAction SilentlyContinue
        Write-Progress -Activity "Downloading $DisplayName" -Completed -ErrorAction SilentlyContinue
        if ($webClient) { $webClient.Dispose() }
    }
}

function Suspend-ConsoleWindow {
    <#
    .SYNOPSIS
        Minimizes the console window so interactive dialogs (auth, installers) appear in foreground.
    .DESCRIPTION
        Call before operations that launch interactive windows (browser auth, installer UIs).
        Call Restore-ConsoleWindow afterwards.
    #>
    [CmdletBinding()]
    param()

    try {
        if (-not ('WindowHelper' -as [type])) {
            Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class WindowHelper {
    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("kernel32.dll")]
    public static extern IntPtr GetConsoleWindow();
    public const int SW_MINIMIZE = 6;
    public const int SW_RESTORE = 9;
    public const int SW_SHOW = 5;
}
'@ -ErrorAction SilentlyContinue
        }
        $hwnd = [WindowHelper]::GetConsoleWindow()
        if ($hwnd -ne [IntPtr]::Zero) {
            [WindowHelper]::ShowWindow($hwnd, [WindowHelper]::SW_MINIMIZE) | Out-Null
        }
    }
    catch {
        Write-Log -Level DEBUG -Message "Could not minimize console: $($_.Exception.Message)"
    }
}

function Restore-ConsoleWindow {
    <#
    .SYNOPSIS
        Restores the console window after an interactive operation.
    #>
    [CmdletBinding()]
    param()

    try {
        if ('WindowHelper' -as [type]) {
            $hwnd = [WindowHelper]::GetConsoleWindow()
            if ($hwnd -ne [IntPtr]::Zero) {
                [WindowHelper]::ShowWindow($hwnd, [WindowHelper]::SW_RESTORE) | Out-Null
            }
        }
    }
    catch {
        Write-Log -Level DEBUG -Message "Could not restore console: $($_.Exception.Message)"
    }
}

function Start-ProcessWithSpinner {
    <#
    .SYNOPSIS
        Runs an external process with an elapsed-time spinner animation.
    .OUTPUTS
        Hashtable with ExitCode and Duration.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string]$FilePath,

        [Parameter(Mandatory)]
        [string[]]$ArgumentList,

        [Parameter(Mandatory)]
        [string]$DisplayName
    )

    Write-Log -Level ACTION -Message "Installing $DisplayName..."
    Write-Log -Level DEBUG -Message "Command: $FilePath $($ArgumentList -join ' ')"

    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    $spinChars = @('|', '/', '-', '\')
    $spinIdx = 0

    $process = Start-Process -FilePath $FilePath -ArgumentList $ArgumentList `
        -PassThru -WindowStyle Hidden

    while (-not $process.HasExited) {
        $elapsed = $stopwatch.Elapsed
        $timeStr = Format-Elapsed $elapsed
        $char = $spinChars[$spinIdx % $spinChars.Length]
        Write-Host -NoNewline "`r  $char Installing... (elapsed: $timeStr)   "
        $spinIdx++
        Start-Sleep -Milliseconds 500
    }

    # Clear the spinner line
    Write-Host "`r$(' ' * 60)`r" -NoNewline
    $stopwatch.Stop()
    $elapsed = $stopwatch.Elapsed
    $exitCode = $process.ExitCode

    Write-Log -Level DEBUG -Message "Exit code: $exitCode | Duration: $($elapsed.TotalSeconds.ToString('F1'))s | Process: $(Split-Path $FilePath -Leaf)"

    return @{
        ExitCode = $exitCode
        Duration = $elapsed
    }
}

function Format-Elapsed {
    <#
    .SYNOPSIS
        Formats a timespan as a human-readable string like "2m 34s" or "5s".
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [timespan]$Elapsed
    )

    if ($Elapsed.TotalMinutes -ge 1) {
        return "{0}m {1:D2}s" -f [math]::Floor($Elapsed.TotalMinutes), $Elapsed.Seconds
    }
    else {
        return "{0:F1}s" -f $Elapsed.TotalSeconds
    }
}

function Complete-Logging {
    <#
    .SYNOPSIS
        Stops the transcript and writes a final log entry.
    #>
    [CmdletBinding()]
    param()

    Write-Log -Level INFO -Message "Log file saved to: $($script:LogFile)"
    Write-Log -Level INFO -Message "Transcript saved to: $($script:TranscriptFile)"

    try {
        Stop-Transcript -ErrorAction Stop | Out-Null
    }
    catch {
        # Transcript may not have been started
    }
}

function Get-LogFilePath {
    <#
    .SYNOPSIS
        Returns the current log file path.
    #>
    return $script:LogFile
}

function Get-TranscriptFilePath {
    <#
    .SYNOPSIS
        Returns the current transcript file path.
    #>
    return $script:TranscriptFile
}

# Export module members
Export-ModuleMember -Function @(
    'Initialize-Logging',
    'Register-Secret',
    'Write-Log',
    'Write-PhaseStart',
    'Write-PhaseEnd',
    'Write-ScriptFooter',
    'Start-FileDownload',
    'Start-ProcessWithSpinner',
    'Format-Elapsed',
    'Complete-Logging',
    'Get-LogFilePath',
    'Get-TranscriptFilePath',
    'Suspend-ConsoleWindow',
    'Restore-ConsoleWindow'
)

#Requires -Version 5.1
<#
.SYNOPSIS
    F&O asset download automation module for UnifiedDevBootstrap.
.DESCRIPTION
    Offers to auto-trigger the "Tools > Download Dynamics 365 FinOps Assets" command
    in Visual Studio, eliminating the manual step after bootstrap completes.
#>

function Start-FnOAssetDownload {
    <#
    .SYNOPSIS
        Offers to launch VS with the F&O asset download command auto-triggered.
    .PARAMETER DevenvExe
        Full path to devenv.exe.
    .PARAMETER OrgInfo
        Hashtable with Dataverse org info (from Connect-Dataverse).
    .PARAMETER UserInputs
        The resolved user inputs hashtable.
    .OUTPUTS
        Hashtable with Status ('Automated', 'Skipped', 'Failed') and detail.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string]$DevenvExe,

        [hashtable]$OrgInfo,
        [hashtable]$UserInputs
    )

    $result = @{
        Status = 'Skipped'
        Detail = ''
    }

    # Validate devenv.exe exists
    if (-not (Test-Path $DevenvExe)) {
        Write-Log -Level WARN -Message "devenv.exe not found at: $DevenvExe"
        $result.Status = 'Failed'
        $result.Detail = 'devenv.exe not found'
        return $result
    }

    # Check if VS is already running
    $devenvProcs = Get-Process -Name 'devenv' -ErrorAction SilentlyContinue
    if ($devenvProcs) {
        Write-Log -Level WARN -Message 'Visual Studio is already running. Cannot auto-trigger asset download.'
        Write-Host ''
        Write-Host '  Visual Studio is already running.' -ForegroundColor Yellow
        Write-Host '  Please use Tools > Download Dynamics 365 FinOps Assets manually.' -ForegroundColor Yellow
        $result.Status = 'Skipped'
        $result.Detail = 'VS already running'
        return $result
    }

    # Prompt user
    Write-Host ''
    Write-Host '  ================================================================' -ForegroundColor Cyan
    Write-Host '  F&O ASSET DOWNLOAD' -ForegroundColor Cyan
    Write-Host '  ================================================================' -ForegroundColor Cyan
    Write-Host ''
    Write-Host '  This script can launch Visual Studio and automatically trigger' -ForegroundColor White
    Write-Host '  the "Download Dynamics 365 FinOps Assets" command for you.' -ForegroundColor White
    Write-Host ''
    Write-Host '  This downloads the F&O extension, system metadata, cross-ref DB,' -ForegroundColor White
    Write-Host '  and trace parser — everything needed to start X++ development.' -ForegroundColor White
    Write-Host ''
    Write-Host '  Would you like to auto-trigger the F&O asset download? (Y/n) ' -ForegroundColor Cyan -NoNewline
    $response = Read-Host

    if ($response -eq 'n' -or $response -eq 'N') {
        Write-Log -Level INFO -Message 'User chose to skip automated F&O asset download'
        $result.Status = 'Skipped'
        $result.Detail = 'User opted out'
        return $result
    }

    # Launch VS with the asset download command
    Write-Log -Level ACTION -Message 'Launching Visual Studio with F&O asset download command...'
    try {
        Start-Process -FilePath $DevenvExe -ArgumentList '/command "Tools.DownloadDynamics365FinOpsAssets"'

        Write-Host ''
        Write-Host '  Visual Studio is launching with the asset download command.' -ForegroundColor Green
        Write-Host '  When VS finishes loading, it will automatically trigger the download.' -ForegroundColor Green
        Write-Host ''
        Write-Host '  WHAT TO EXPECT:' -ForegroundColor Yellow
        Write-Host '  1. VS will open and load (may take 30-60 seconds)' -ForegroundColor White
        Write-Host '  2. A login dialog will appear:' -ForegroundColor White
        Write-Host '     - Authentication Type: select "Office 365"' -ForegroundColor White
        Write-Host '     - Check "Display list of available organizations"' -ForegroundColor White

        $userEmail = if ($OrgInfo) { $OrgInfo['UserEmail'] } else { '<your account>' }
        $friendlyName = if ($OrgInfo) { $OrgInfo['FriendlyName'] } else { '<your environment>' }

        Write-Host "     - Sign in with: $userEmail" -ForegroundColor White
        Write-Host "     - Select organization: $friendlyName" -ForegroundColor White
        Write-Host '  3. Click OK to begin downloading F&O assets' -ForegroundColor White
        Write-Host '  4. Monitor progress in VS Output pane (View > Output)' -ForegroundColor White
        Write-Host ''

        Write-Log -Level OK -Message 'Visual Studio launched with F&O asset download command'
        $result.Status = 'Automated'
        $result.Detail = 'VS launched with /command'
        return $result
    }
    catch {
        Write-Log -Level WARN -Message "Failed to launch VS with command: $($_.Exception.Message)"
        Write-Host ''
        Write-Host "  Could not launch VS automatically: $($_.Exception.Message)" -ForegroundColor Yellow
        Write-Host '  Please launch VS manually and use Tools > Download Dynamics 365 FinOps Assets.' -ForegroundColor Yellow
        $result.Status = 'Failed'
        $result.Detail = $_.Exception.Message
        return $result
    }
}

Export-ModuleMember -Function @(
    'Start-FnOAssetDownload'
)

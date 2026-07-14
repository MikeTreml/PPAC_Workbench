#Requires -Version 5.1
<#
.SYNOPSIS
    Power Platform environment provisioning module for UnifiedDevBootstrap.
.DESCRIPTION
    Provides functions to install the PP Admin module, authenticate, query locations,
    create a new UDE (Unified Developer Experience) environment, and poll for completion.
    Only used when EnvironmentMode = CreateNew.
#>

function Install-PPAdminModule {
    <#
    .SYNOPSIS
        Installs and imports Microsoft.PowerApps.Administration.PowerShell.
    .PARAMETER ModuleName
        The module name to install. Default: Microsoft.PowerApps.Administration.PowerShell
    #>
    [CmdletBinding()]
    param(
        [string]$ModuleName = 'Microsoft.PowerApps.Administration.PowerShell'
    )

    # Warn if running on PS 7+ (module is designed for PS 5.1)
    if ($PSVersionTable.PSVersion.Major -ge 7) {
        Write-Log -Level WARN -Message "PowerShell $($PSVersionTable.PSVersion) detected. The PP Admin module works best on PS 5.1."
        Write-Log -Level WARN -Message 'Some cmdlets may behave unexpectedly on PS 7+.'
    }

    # Check if already available
    $existing = Get-Module -Name $ModuleName -ListAvailable -ErrorAction SilentlyContinue
    if ($existing) {
        Write-Log -Level OK -Message "$ModuleName is already installed (v$($existing.Version | Select-Object -First 1))"
    }
    else {
        Write-Log -Level ACTION -Message "Installing $ModuleName..."

        # Ensure NuGet provider is available
        $nuget = Get-PackageProvider -Name NuGet -ErrorAction SilentlyContinue
        if (-not $nuget -or $nuget.Version -lt [version]'2.8.5.201') {
            Write-Log -Level ACTION -Message 'Installing NuGet package provider...'
            Install-PackageProvider -Name NuGet -MinimumVersion 2.8.5.201 -Force -Scope CurrentUser | Out-Null
        }

        Install-Module -Name $ModuleName -Scope CurrentUser -Force -AllowClobber -ErrorAction Stop
        Write-Log -Level OK -Message "$ModuleName installed successfully"
    }

    # Import the module
    Write-Log -Level ACTION -Message "Importing $ModuleName..."
    Import-Module -Name $ModuleName -Force -ErrorAction Stop

    # Verify key cmdlet is available
    $cmdlet = Get-Command -Name 'New-AdminPowerAppEnvironment' -ErrorAction SilentlyContinue
    if (-not $cmdlet) {
        throw "Module imported but New-AdminPowerAppEnvironment cmdlet not found. The module may be corrupt -- try: Remove-Module $ModuleName then Install-Module $ModuleName -Force"
    }

    Write-Log -Level OK -Message 'PP Admin module imported and verified'
}

function Connect-PPAdmin {
    <#
    .SYNOPSIS
        Authenticates to Power Platform admin APIs via Add-PowerAppsAccount.
    .PARAMETER Endpoint
        The PP admin endpoint. Default: prod
    #>
    [CmdletBinding()]
    param(
        [string]$Endpoint = 'prod'
    )

    Write-Log -Level ACTION -Message "Authenticating to Power Platform ($($Endpoint) endpoint)..."
    Write-Log -Level INFO -Message 'A browser window will open for authentication.'

    Suspend-ConsoleWindow
    try {
        Add-PowerAppsAccount -Endpoint $Endpoint -ErrorAction Stop
    }
    catch {
        Restore-ConsoleWindow
        $msg = $_.Exception.Message
        if ($msg -match 'cancelled|canceled') {
            throw 'Power Platform authentication was cancelled by the user.'
        }
        elseif ($msg -match 'permission|unauthorized|forbidden|403') {
            throw "Power Platform authentication failed: insufficient permissions. You need Power Platform Admin or Environment Maker role. Details: $msg"
        }
        else {
            throw "Power Platform authentication failed: $msg"
        }
    }
    Restore-ConsoleWindow

    # Validate session by querying environments (no -Top param — just list and take first)
    Write-Log -Level ACTION -Message 'Validating Power Platform admin session...'
    try {
        $testEnvs = Get-AdminPowerAppEnvironment -ErrorAction Stop
        $envCount = @($testEnvs).Count
        Write-Log -Level OK -Message "Power Platform admin session validated ($envCount environments accessible)"
    }
    catch {
        throw "Authentication succeeded but could not query environments. You may not have Power Platform Admin rights. Details: $($_.Exception.Message)"
    }
}

function Get-PPEnvironmentLocations {
    <#
    .SYNOPSIS
        Queries available environment locations and presents an interactive menu.
    .PARAMETER CommonLocations
        Fallback list of location names if the API query fails.
    .OUTPUTS
        Hashtable with LocationName and RegionName (RegionName can be $null).
    #>
    [CmdletBinding()]
    param(
        [string[]]$CommonLocations = @('unitedstates','canada','europe','asia','australia','japan','india','unitedkingdom','france','germany','switzerland','southamerica')
    )

    $useFallback = $false
    $locations = $null

    try {
        Write-Log -Level ACTION -Message 'Querying available environment locations...'
        $locations = Get-AdminPowerAppEnvironmentLocations -ErrorAction Stop

        if (-not $locations -or @($locations).Count -eq 0) {
            Write-Log -Level WARN -Message 'Location query returned empty results. Using common locations.'
            $useFallback = $true
        }
    }
    catch {
        Write-Log -Level WARN -Message "Could not query locations from API: $($_.Exception.Message)"
        Write-Log -Level WARN -Message 'Using common location list as fallback.'
        $useFallback = $true
    }

    if ($useFallback) {
        # Fallback mode — simple location list, no region selection
        Write-Host ''
        Write-Host '  Select a geographic location for your environment:' -ForegroundColor White
        for ($i = 0; $i -lt $CommonLocations.Count; $i++) {
            Write-Host "    [$($i + 1)] $($CommonLocations[$i])" -ForegroundColor Gray
        }

        while ($true) {
            $raw = Read-Host "  Enter choice [1-$($CommonLocations.Count)] (default: 1)"
            if ([string]::IsNullOrWhiteSpace($raw)) {
                return @{ LocationName = $CommonLocations[0]; RegionName = $null }
            }
            $num = 0
            if ([int]::TryParse($raw, [ref]$num) -and $num -ge 1 -and $num -le $CommonLocations.Count) {
                return @{ LocationName = $CommonLocations[$num - 1]; RegionName = $null }
            }
            Write-Host "  Invalid choice. Enter a number 1-$($CommonLocations.Count)." -ForegroundColor Yellow
        }
    }

    # Live API mode — present locations with optional region drill-down
    $locationList = @($locations)
    Write-Host ''
    Write-Host '  Select a geographic location for your environment:' -ForegroundColor White
    for ($i = 0; $i -lt $locationList.Count; $i++) {
        $locName = $locationList[$i].LocationName
        $displayName = if ($locationList[$i].LocationDisplayName) { " ($($locationList[$i].LocationDisplayName))" } else { '' }
        Write-Host "    [$($i + 1)] $locName$displayName" -ForegroundColor Gray
    }

    $selectedLocation = $null
    while ($true) {
        $raw = Read-Host "  Enter choice [1-$($locationList.Count)] (default: 1)"
        if ([string]::IsNullOrWhiteSpace($raw)) {
            $selectedLocation = $locationList[0]
            break
        }
        $num = 0
        if ([int]::TryParse($raw, [ref]$num) -and $num -ge 1 -and $num -le $locationList.Count) {
            $selectedLocation = $locationList[$num - 1]
            break
        }
        Write-Host "  Invalid choice. Enter a number 1-$($locationList.Count)." -ForegroundColor Yellow
    }

    $selectedRegion = $null

    # Offer Azure region selection if regions are available
    $regions = $selectedLocation.AvailableRegions
    if ($regions -and @($regions).Count -gt 0) {
        $regionList = @($regions)
        Write-Host ''
        Write-Host "  Available Azure regions in '$($selectedLocation.LocationName)':" -ForegroundColor White
        for ($i = 0; $i -lt $regionList.Count; $i++) {
            $regName = $regionList[$i].RegionName
            $regDisplay = if ($regionList[$i].RegionDisplayName) { " ($($regionList[$i].RegionDisplayName))" } else { '' }
            Write-Host "    [$($i + 1)] $regName$regDisplay" -ForegroundColor Gray
        }
        Write-Host ''
        $raw = Read-Host '  Select a specific Azure region, or press Enter for default'
        if (-not [string]::IsNullOrWhiteSpace($raw)) {
            $num = 0
            if ([int]::TryParse($raw, [ref]$num) -and $num -ge 1 -and $num -le $regionList.Count) {
                $selectedRegion = $regionList[$num - 1].RegionName
            }
            else {
                Write-Host '  Invalid selection, using default region.' -ForegroundColor Yellow
            }
        }
    }

    Write-Log -Level INFO -Message "Selected location: $($selectedLocation.LocationName), region: $(if ($selectedRegion) { $selectedRegion } else { '(default)' })"

    return @{
        LocationName = $selectedLocation.LocationName
        RegionName   = $selectedRegion
    }
}

function New-UDEEnvironment {
    <#
    .SYNOPSIS
        Creates a new UDE (Unified Developer Experience) Power Platform environment.
    .PARAMETER DisplayName
        The display name for the new environment (max 18 chars).
    .PARAMETER LocationName
        The geographic location (e.g., unitedstates).
    .PARAMETER RegionName
        Optional Azure region within the location (e.g., eastus).
    .PARAMETER TemplateId
        The F&O template ID (e.g., D365_FinOps_Finance).
    .PARAMETER Sku
        Environment SKU: Sandbox, Production, or Trial.
    .PARAMETER DemoData
        Whether to include demo data ($true/$false).
    .OUTPUTS
        Hashtable with EnvironmentId and EnvironmentName.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string]$DisplayName,

        [Parameter(Mandatory)]
        [string]$LocationName,

        [string]$RegionName,

        [Parameter(Mandatory)]
        [string]$TemplateId,

        [ValidateSet('Sandbox', 'Production', 'Trial')]
        [string]$Sku = 'Sandbox',

        [bool]$DemoData = $false
    )

    Write-Log -Level ACTION -Message "Creating Power Platform environment '$DisplayName'..."
    Write-Log -Level INFO -Message "  Template: $TemplateId"
    Write-Log -Level INFO -Message "  Location: $LocationName$(if ($RegionName) { " ($RegionName)" })"
    Write-Log -Level INFO -Message "  SKU: $Sku"
    Write-Log -Level INFO -Message "  Demo data: $DemoData"

    # Build template metadata as a PSCustomObject via here-string + ConvertFrom-Json.
    # The parameters field is a pipe-delimited string, NOT nested JSON.
    $demoDataValue = if ($DemoData) { 'true' } else { 'false' }
    $templateMetadataJson = @"
{
  "PostProvisioningPackages": [
    {
      "applicationUniqueName": "msdyn_FinanceAndOperationsProvisioningAppAnchor",
      "parameters": "DevToolsEnabled=true|DemoDataEnabled=$demoDataValue"
    }
  ]
}
"@
    $templateMetadataObj = $templateMetadataJson | ConvertFrom-Json
    Write-Log -Level DEBUG -Message "TemplateMetadata JSON: $templateMetadataJson"

    # Build cmdlet arguments
    $createArgs = @{
        DisplayName         = $DisplayName
        LocationName        = $LocationName
        EnvironmentSku      = $Sku
        ProvisionDatabase   = $true
        Templates           = $TemplateId
        TemplateMetadata    = $templateMetadataObj
        WaitUntilFinished   = $false
    }

    if ($RegionName) {
        $createArgs.RegionName = $RegionName
    }

    # Log the exact arguments being sent (helps debug parameter issues)
    Write-Log -Level DEBUG -Message 'New-AdminPowerAppEnvironment arguments:'
    foreach ($key in $createArgs.Keys) {
        $val = $createArgs[$key]
        Write-Log -Level DEBUG -Message "  $key = $val"
    }

    try {
        $result = New-AdminPowerAppEnvironment @createArgs -ErrorAction Stop
    }
    catch {
        $msg = $_.Exception.Message
        if ($msg -match 'capacity|insufficient|quota') {
            throw "Environment creation failed: Insufficient capacity. Your tenant may not have enough add-on capacity for this SKU. Contact your Power Platform admin. Details: $msg"
        }
        elseif ($msg -match 'already exists|duplicate|conflict') {
            throw "Environment creation failed: An environment named '$DisplayName' may already exist. Choose a different display name. Details: $msg"
        }
        elseif ($msg -match 'license|entitlement') {
            throw "Environment creation failed: Missing required license. Ensure your tenant has the appropriate Dynamics 365 license for template '$TemplateId'. Details: $msg"
        }
        elseif ($msg -match 'permission|unauthorized|forbidden') {
            throw "Environment creation failed: Insufficient permissions. You need Power Platform Admin role to create environments. Details: $msg"
        }
        else {
            throw "Environment creation failed: $msg"
        }
    }

    # Dump the raw result for debugging — the PP Admin cmdlets return varied structures
    if (-not $result) {
        throw 'Environment creation returned null. The cmdlet may have failed silently. Check the Power Platform admin center.'
    }

    Write-Log -Level DEBUG -Message "Result type: $($result.GetType().FullName)"

    # Dump all top-level properties
    try {
        $resultProps = $result | Get-Member -MemberType Properties -ErrorAction SilentlyContinue
        if ($resultProps) {
            foreach ($prop in $resultProps) {
                $propVal = $result.($prop.Name)
                $propStr = if ($null -eq $propVal) { '(null)' }
                           elseif ($propVal -is [string] -or $propVal -is [int] -or $propVal -is [bool]) { "$propVal" }
                           else { $propVal.GetType().Name }
                Write-Log -Level DEBUG -Message "  Result.$($prop.Name) = $propStr"
            }
        }
        else {
            # Might be a simple object or hashtable
            Write-Log -Level DEBUG -Message "  Result (raw): $($result | ConvertTo-Json -Depth 3 -Compress -ErrorAction SilentlyContinue)"
        }
    }
    catch {
        Write-Log -Level DEBUG -Message "  Could not enumerate result properties: $($_.Exception.Message)"
    }

    # Check for error response — PP Admin cmdlets often return error objects instead of throwing.
    # The shape is typically: { Code: 400, Description: "Bad Request", Error: { code: "...", message: "..." } }
    # 2xx codes (200, 202, etc.) are success — only treat 4xx/5xx as errors.
    $errorCode = $null
    $errorMsg = $null
    $httpCode = 0

    if ($result.PSObject.Properties['Code'] -and $result.Code) {
        if ([int]::TryParse("$($result.Code)", [ref]$httpCode) -and $httpCode -ge 400) {
            $errorCode = $result.Code
        }
        else {
            Write-Log -Level DEBUG -Message "HTTP status $($result.Code) -- treating as success"
        }
    }
    # Only capture Description/Message/Error when we have an error code
    if ($errorCode) {
        if ($result.PSObject.Properties['Description'] -and $result.Description) {
            $errorMsg = $result.Description
        }
        if ($result.PSObject.Properties['Message'] -and $result.Message) {
            $errorMsg = $result.Message
        }
    }

    # .Error is often a nested object — serialize it to get the real message
    if ($result.PSObject.Properties['Error'] -and $result.Error) {
        $errorObj = $result.Error
        $errorDetail = $null

        # Try nested .code and .message properties (common REST API error shape)
        if ($errorObj -is [string]) {
            $errorDetail = $errorObj
        }
        else {
            try {
                # Try .message first (most common)
                if ($errorObj.PSObject.Properties['message'] -and $errorObj.message) {
                    $errorDetail = $errorObj.message
                }
                # Try .code for context
                if ($errorObj.PSObject.Properties['code'] -and $errorObj.code) {
                    $errorDetail = "[$($errorObj.code)] $errorDetail"
                }
                # If still nothing, serialize the whole Error object
                if (-not $errorDetail) {
                    $errorDetail = $errorObj | ConvertTo-Json -Depth 4 -Compress -ErrorAction SilentlyContinue
                }
            }
            catch {
                $errorDetail = "$errorObj"
            }
        }

        if ($errorDetail) {
            $errorMsg = if ($errorMsg) { "$errorMsg -- $errorDetail" } else { $errorDetail }
        }
    }

    if ($result.PSObject.Properties['Errors'] -and $result.Errors) {
        $errorsStr = ($result.Errors | ForEach-Object { "$_" }) -join '; '
        $errorMsg = if ($errorMsg) { "$errorMsg | $errorsStr" } else { $errorsStr }
    }

    if ($errorCode -or $errorMsg) {
        $combinedError = @($errorCode, $errorMsg) -join ' - '
        Write-Log -Level ERROR -Message "API returned error: $combinedError"

        if ($combinedError -match 'capacity|insufficient|quota') {
            throw "Environment creation failed: Insufficient capacity. Details: $combinedError"
        }
        elseif ($combinedError -match 'already exists|duplicate|conflict') {
            throw "Environment creation failed: Name conflict for '$DisplayName'. Details: $combinedError"
        }
        elseif ($combinedError -match 'license|entitlement') {
            throw "Environment creation failed: Missing license for '$TemplateId'. Details: $combinedError"
        }
        else {
            throw "Environment creation failed: $combinedError"
        }
    }

    # For 2xx responses, dump the full JSON so we can see the complete structure
    try {
        $fullJson = $result | ConvertTo-Json -Depth 6 -ErrorAction SilentlyContinue
        Write-Log -Level DEBUG -Message "Full API response JSON:"
        foreach ($line in ($fullJson -split "`n")) {
            Write-Log -Level DEBUG -Message "  $line"
        }
    }
    catch {
        Write-Log -Level DEBUG -Message "  Could not serialize full response: $($_.Exception.Message)"
    }

    # --- Parse the Location header (most reliable source for 202 responses) ---
    $envId = $null
    $envName = $null
    $operationUrl = $null
    $guidPattern = '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}'

    # Try to extract from response Headers (a Dictionary<string,string>, NOT a hashtable).
    # Use the indexer ['key'] which works on both Dictionary and hashtable.
    if ($result.PSObject.Properties['Headers'] -and $result.Headers) {
        $hdrs = $result.Headers

        # Primary: x-ms-target-environment-name header contains the env ID directly
        try {
            $targetEnvName = $hdrs['x-ms-target-environment-name']
            if ($targetEnvName -and $targetEnvName -match "^$guidPattern$") {
                $envId = $targetEnvName
                Write-Log -Level INFO -Message "Environment ID (from x-ms-target-environment-name header): $envId"
            }
        }
        catch {
            Write-Log -Level DEBUG -Message "Could not read x-ms-target-environment-name header: $($_.Exception.Message)"
        }

        # Also parse the Location header for the operation URL (used for REST polling)
        try {
            $locationRaw = $hdrs['Location']
            if ($locationRaw) {
                # Decode JSON unicode escapes (\u0026 -> &) in case it is still encoded
                $operationUrl = [System.Text.RegularExpressions.Regex]::Replace(
                    $locationRaw,
                    '\\u([0-9a-fA-F]{4})',
                    { param($m) [char][int]('0x' + $m.Groups[1].Value) }
                )
                Write-Log -Level INFO -Message "Operation URL: $operationUrl"

                # Fallback env ID extraction from Location URL
                if (-not $envId -and $operationUrl -match "/environments/($guidPattern)") {
                    $envId = $Matches[1]
                    Write-Log -Level INFO -Message "Environment ID (from Location URL): $envId"
                }
            }
        }
        catch {
            Write-Log -Level DEBUG -Message "Could not read Location header: $($_.Exception.Message)"
        }
    }

    # Fallback: try direct properties on the result object
    if (-not $envId -and $result.PSObject.Properties['EnvironmentName']) {
        $envId = $result.EnvironmentName
    }
    if (-not $envId -and $result.PSObject.Properties['Id']) {
        $envId = $result.Id
    }
    if (-not $envId -and $result.PSObject.Properties['Name']) {
        $envId = $result.Name
    }
    if (-not $envId -and $result.PSObject.Properties['Properties']) {
        $props = $result.Properties
        if ($props.PSObject.Properties['environmentId']) {
            $envId = $props.environmentId
        }
    }

    # Extract friendly name
    if ($result.PSObject.Properties['DisplayName']) {
        $envName = $result.DisplayName
    }
    elseif ($result.PSObject.Properties['Properties'] -and $result.Properties.PSObject.Properties['displayName']) {
        $envName = $result.Properties.displayName
    }
    else {
        $envName = $DisplayName
    }

    if (-not $envId) {
        $resultJson = '<could not serialize>'
        try { $resultJson = $result | ConvertTo-Json -Depth 6 -Compress } catch {}
        throw "Environment creation returned a result but could not extract the environment ID. Full API response: $resultJson"
    }

    Write-Log -Level OK -Message "Environment creation initiated: $envName (ID: $envId)"

    return @{
        EnvironmentId   = $envId
        EnvironmentName = $envName
        OperationUrl    = $operationUrl
    }
}

function Wait-UDEEnvironment {
    <#
    .SYNOPSIS
        Polls a provisioning environment until ready, failed, or timed out.
    .PARAMETER EnvironmentId
        The environment ID to poll.
    .PARAMETER OperationUrl
        Optional BAP API operation URL from the 202 Location header. Used for
        direct REST polling (avoids cmdlet parsing bugs during early provisioning).
    .PARAMETER TimeoutMinutes
        Maximum minutes to wait before returning a timeout result.
    .PARAMETER PollIntervalSeconds
        Seconds between each poll. Default: 60.
    .OUTPUTS
        Hashtable with Status (Succeeded/Timeout/Failed), DataverseUrl, ElapsedMinutes.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [string]$EnvironmentId,

        [string]$OperationUrl,

        [int]$TimeoutMinutes = 90,

        [int]$PollIntervalSeconds = 60
    )

    Write-Log -Level INFO -Message "Polling environment $EnvironmentId for provisioning completion..."
    Write-Log -Level INFO -Message "Timeout: $TimeoutMinutes minutes | Poll interval: ${PollIntervalSeconds}s"

    # Determine polling method
    if ($OperationUrl) {
        Write-Log -Level INFO -Message 'Will poll via Get-AdminPowerAppOperationStatus using operation URL.'
    }
    else {
        Write-Log -Level INFO -Message 'No operation URL available. Will poll via Get-AdminPowerAppEnvironment.'
    }

    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    $spinChars = @('|', '/', '-', '\')
    $spinIdx = 0
    $lastMilestone = 0
    $pollErrors = 0
    $lastPollWarnTime = [datetime]::MinValue

    # Milestone messages shown every 15 minutes
    $milestoneMessages = @(
        'Still provisioning -- this is normal for F&O environments.',
        'Provisioning continues. F&O environments typically take 1-3 hours.',
        'Approaching the typical completion window. Hang tight!',
        'Still going. Some environments take longer depending on region and load.',
        'Provisioning is taking longer than usual but may still succeed.',
        'Extended provisioning time. The environment will be checked until timeout.'
    )

    while ($true) {
        $elapsedMinutes = [math]::Floor($stopwatch.Elapsed.TotalMinutes)

        # Check timeout
        if ($elapsedMinutes -ge $TimeoutMinutes) {
            $stopwatch.Stop()
            Write-Host "`r$(' ' * 80)`r" -NoNewline
            Write-Log -Level WARN -Message "Provisioning timeout reached after $elapsedMinutes minutes."
            return @{
                Status         = 'Timeout'
                EnvironmentId  = $EnvironmentId
                DataverseUrl   = $null
                ElapsedMinutes = $elapsedMinutes
            }
        }

        # Milestone messages every 15 minutes
        $currentMilestone = [math]::Floor($elapsedMinutes / 15)
        if ($currentMilestone -gt $lastMilestone -and $currentMilestone -le $milestoneMessages.Count) {
            Write-Host "`r$(' ' * 80)`r" -NoNewline
            Write-Log -Level INFO -Message $milestoneMessages[$currentMilestone - 1]
            $lastMilestone = $currentMilestone
        }

        # --- Poll via REST operation URL (preferred) or cmdlet (fallback) ---
        $provState = $null
        $instanceUrl = $null
        $pollSuccess = $false

        # Method 1: Get-AdminPowerAppOperationStatus with the operation URL
        if ($OperationUrl) {
            try {
                $opResult = Get-AdminPowerAppOperationStatus -OperationStatusUrl $OperationUrl -ErrorAction Stop
                $pollSuccess = $true
                $pollErrors = 0

                if ($opResult) {
                    # Dump every poll response until we get a state (helps diagnose structure)
                    if (-not $provState) {
                        try {
                            $opJson = $opResult | ConvertTo-Json -Depth 5 -Compress -ErrorAction SilentlyContinue
                            Write-Log -Level DEBUG -Message "Operation status response: $opJson"
                        }
                        catch {}
                    }

                    # The cmdlet may return a wrapper: { Code: 200, Internal: { Content... } }
                    # Or it may return the raw operation object directly.
                    # Try to unwrap if we see the wrapper pattern.
                    $opBody = $opResult
                    if ($opResult.PSObject.Properties['Internal'] -and $opResult.Internal) {
                        # Try to parse the Internal.Content as JSON for the real body
                        $internalContent = $null
                        if ($opResult.Internal.PSObject.Properties['Content'] -and $opResult.Internal.Content) {
                            try {
                                $contentStr = [System.Text.Encoding]::UTF8.GetString($opResult.Internal.Content)
                                if ($contentStr) {
                                    $internalContent = $contentStr | ConvertFrom-Json -ErrorAction SilentlyContinue
                                }
                            }
                            catch {}
                        }
                        # Also try RawContent body (after the headers)
                        if (-not $internalContent -and $opResult.Internal.PSObject.Properties['RawContent'] -and $opResult.Internal.RawContent) {
                            try {
                                $rawContent = $opResult.Internal.RawContent
                                # RawContent includes HTTP headers then a blank line then body
                                $bodyStart = $rawContent.IndexOf("`r`n`r`n")
                                if ($bodyStart -ge 0) {
                                    $bodyJson = $rawContent.Substring($bodyStart + 4)
                                    if ($bodyJson.Trim()) {
                                        $internalContent = $bodyJson | ConvertFrom-Json -ErrorAction SilentlyContinue
                                    }
                                }
                            }
                            catch {}
                        }
                        if ($internalContent) {
                            $opBody = $internalContent
                            Write-Log -Level DEBUG -Message "Unwrapped operation body from Internal"
                        }
                    }

                    # Extract state from the (possibly unwrapped) operation body
                    # BAP API format: { "state": { "id": "Running" } } or { "state": "Succeeded" }
                    if ($opBody.PSObject.Properties['state'] -and $opBody.state) {
                        $provState = if ($opBody.state -is [string]) { $opBody.state }
                                     elseif ($opBody.state.PSObject.Properties['id'] -and $opBody.state.id) { $opBody.state.id }
                                     else { "$($opBody.state)" }
                    }
                    elseif ($opBody.PSObject.Properties['State'] -and $opBody.State) {
                        $provState = "$($opBody.State)"
                    }
                    elseif ($opBody.PSObject.Properties['status'] -and $opBody.status) {
                        $provState = "$($opBody.status)"
                    }
                    elseif ($opBody.PSObject.Properties['provisioningState'] -and $opBody.provisioningState) {
                        $provState = $opBody.provisioningState
                    }
                    elseif ($opBody.PSObject.Properties['Properties'] -and $opBody.Properties.PSObject.Properties['provisioningState']) {
                        $provState = $opBody.Properties.provisioningState
                    }

                    # Normalize common state values
                    if ($provState) {
                        $provState = switch -Wildcard ($provState.ToLower()) {
                            'succeeded'    { 'Succeeded' }
                            'running'      { 'Provisioning' }
                            'provisioning' { 'Provisioning' }
                            'notstarted'   { 'NotStarted' }
                            'failed'       { 'Failed' }
                            default        { $provState }
                        }
                    }

                    Write-Log -Level DEBUG -Message "Operation poll state: $provState"
                }
            }
            catch {
                $errMsg = $_.Exception.Message
                Write-Log -Level DEBUG -Message "Operation status poll failed: $errMsg"
                # If the cmdlet doesn't exist or URL is rejected, fall through to Method 2
                if ($errMsg -match 'not recognized|CommandNotFoundException') {
                    Write-Log -Level WARN -Message 'Get-AdminPowerAppOperationStatus not available. Switching to cmdlet polling.'
                    $OperationUrl = $null
                }
            }
        }

        # Method 2: Cmdlet fallback (SilentlyContinue to avoid ToTimeSpan bugs)
        if (-not $pollSuccess) {
            $env = $null
            try {
                $env = Get-AdminPowerAppEnvironment -EnvironmentName $EnvironmentId -ErrorAction SilentlyContinue
            }
            catch {
                $env = $null
            }

            if (-not $env) {
                $pollErrors++
                # Log a warning every 5 minutes (not every poll) to avoid log spam
                $now = Get-Date
                if (($now - $lastPollWarnTime).TotalMinutes -ge 5) {
                    $elapsed = Format-Elapsed $stopwatch.Elapsed
                    Write-Host "`r$(' ' * 80)`r" -NoNewline
                    Write-Log -Level WARN -Message "Cmdlet cannot query environment yet ($pollErrors poll failures, $elapsed elapsed). This is normal during early provisioning. Will keep retrying until timeout..."
                    $lastPollWarnTime = $now
                }
                Start-Sleep -Seconds $PollIntervalSeconds
                continue
            }

            $pollErrors = 0
            $pollSuccess = $true

            # On first successful cmdlet poll, dump the response for debugging
            if ($spinIdx -le 1) {
                try {
                    $envJson = $env | ConvertTo-Json -Depth 4 -Compress -ErrorAction SilentlyContinue
                    Write-Log -Level DEBUG -Message "Environment cmdlet response: $envJson"
                }
                catch {
                    Write-Log -Level DEBUG -Message "Could not serialize env response: $($_.Exception.Message)"
                }
            }

            if ($env.Properties -and $env.Properties.provisioningState) {
                $provState = $env.Properties.provisioningState
            }
            elseif ($env.ProvisioningState) {
                $provState = $env.ProvisioningState
            }
            # Some module versions nest it differently
            elseif ($env.Internal -and $env.Internal.Properties -and $env.Internal.Properties.provisioningState) {
                $provState = $env.Internal.Properties.provisioningState
            }

            if ($env.Properties -and $env.Properties.linkedEnvironmentMetadata -and $env.Properties.linkedEnvironmentMetadata.instanceUrl) {
                $instanceUrl = $env.Properties.linkedEnvironmentMetadata.instanceUrl
            }
            # Fallback: check Internal properties path
            elseif ($env.Internal -and $env.Internal.Properties -and $env.Internal.Properties.linkedEnvironmentMetadata -and $env.Internal.Properties.linkedEnvironmentMetadata.instanceUrl) {
                $instanceUrl = $env.Internal.Properties.linkedEnvironmentMetadata.instanceUrl
            }

            # If we have a Dataverse URL but provState is still null, the environment is ready
            if (-not $provState -and $instanceUrl) {
                Write-Log -Level INFO -Message "Dataverse URL found ($instanceUrl) but provisioningState is null -- treating as Succeeded."
                $provState = 'Succeeded'
            }
        }

        # Check for success
        if ($provState -eq 'Succeeded') {
            $stopwatch.Stop()
            Write-Host "`r$(' ' * 80)`r" -NoNewline
            Write-Log -Level OK -Message "Environment provisioned successfully in $([math]::Ceiling($stopwatch.Elapsed.TotalMinutes)) minutes!"

            # If we got success via REST, we still need the Dataverse URL from the environment
            if (-not $instanceUrl) {
                Write-Log -Level ACTION -Message 'Retrieving Dataverse URL from environment metadata...'
                try {
                    $envDetail = Get-AdminPowerAppEnvironment -EnvironmentName $EnvironmentId -ErrorAction SilentlyContinue
                    if ($envDetail -and $envDetail.Properties -and $envDetail.Properties.linkedEnvironmentMetadata) {
                        $instanceUrl = $envDetail.Properties.linkedEnvironmentMetadata.instanceUrl
                    }
                }
                catch {
                    Write-Log -Level DEBUG -Message "Could not retrieve env details: $($_.Exception.Message)"
                }
            }

            if (-not $instanceUrl) {
                Write-Log -Level WARN -Message 'Environment is ready but Dataverse URL was not found in metadata.'
                Write-Log -Level WARN -Message 'You may need to find it in the Power Platform admin center.'
            }

            return @{
                Status         = 'Succeeded'
                EnvironmentId  = $EnvironmentId
                DataverseUrl   = $instanceUrl
                ElapsedMinutes = [math]::Ceiling($stopwatch.Elapsed.TotalMinutes)
            }
        }

        # Check for failure
        if ($provState -eq 'Failed' -or $provState -eq 'Error') {
            $stopwatch.Stop()
            $errorDetail = 'Unknown error'
            try {
                $envDetail = Get-AdminPowerAppEnvironment -EnvironmentName $EnvironmentId -ErrorAction SilentlyContinue
                if ($envDetail -and $envDetail.Properties -and $envDetail.Properties.provisioningError) {
                    $errorDetail = $envDetail.Properties.provisioningError
                }
            }
            catch {}
            throw "Environment provisioning failed with state '$provState'. Details: $errorDetail"
        }

        # Show spinner
        $timeStr = Format-Elapsed $stopwatch.Elapsed
        $char = $spinChars[$spinIdx % $spinChars.Length]
        $stateDisplay = if ($provState) { $provState } else { 'Initializing' }
        Write-Host -NoNewline "`r  $char Provisioning environment... (elapsed: $timeStr, status: $stateDisplay)   "
        $spinIdx++

        Start-Sleep -Seconds $PollIntervalSeconds
    }
}

function Invoke-PPEnvironmentProvisioning {
    <#
    .SYNOPSIS
        Orchestrates the full environment provisioning flow: install module, auth, create, wait.
    .DESCRIPTION
        Location, region, and other environment settings are expected in UserInputs
        (collected during Phase 0). This function handles module install, auth, create, and poll.
    .PARAMETER Config
        The loaded defaults.json configuration object.
    .PARAMETER UserInputs
        The resolved user inputs hashtable (must contain PPTemplate, PPDisplayName, PPLocation, etc.).
    .OUTPUTS
        Hashtable with Status, DataverseUrl, EnvironmentId, FriendlyName, ElapsedMinutes.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [PSObject]$Config,

        [Parameter(Mandatory)]
        [hashtable]$UserInputs
    )

    $ppConfig = $Config.powerPlatformEnvironment

    # Upfront warning about provisioning time
    Write-Host ''
    Write-Host '  ================================================================' -ForegroundColor Yellow
    Write-Host '  >>>  F&O environment provisioning typically takes 1-3 hours.  <<<' -ForegroundColor Yellow
    Write-Host "  >>>  Timeout is set to $($UserInputs['PPTimeoutMinutes']) minutes.                         <<<" -ForegroundColor Yellow
    Write-Host '  >>>  The script will poll automatically and show progress.    <<<' -ForegroundColor Yellow
    Write-Host '  ================================================================' -ForegroundColor Yellow
    Write-Host ''

    # Step 1: Install PP Admin module
    Write-Log -Level INFO -Message '--- Step 1/3: Installing Power Platform Admin module ---'
    Install-PPAdminModule -ModuleName $ppConfig.adminModuleName

    # Step 2: Authenticate
    Write-Log -Level INFO -Message '--- Step 2/3: Authenticating to Power Platform ---'
    Connect-PPAdmin -Endpoint $ppConfig.adminEndpoint

    # Step 3: Create environment
    Write-Log -Level INFO -Message '--- Step 3/3: Creating environment and waiting for provisioning ---'

    $regionName = $UserInputs['PPRegion']  # May be $null

    $createResult = New-UDEEnvironment `
        -DisplayName $UserInputs['PPDisplayName'] `
        -LocationName $UserInputs['PPLocation'] `
        -RegionName $regionName `
        -TemplateId $UserInputs['PPTemplate'] `
        -Sku 'Sandbox' `
        -DemoData ($UserInputs['PPDemoData'] -eq 'Yes')

    # Wait for provisioning (pass operation URL for direct REST polling)
    $waitArgs = @{
        EnvironmentId      = $createResult.EnvironmentId
        TimeoutMinutes     = $UserInputs['PPTimeoutMinutes']
        PollIntervalSeconds = $ppConfig.pollIntervalSeconds
    }
    if ($createResult.OperationUrl) {
        $waitArgs.OperationUrl = $createResult.OperationUrl
    }
    $waitResult = Wait-UDEEnvironment @waitArgs

    return @{
        Status         = $waitResult.Status
        DataverseUrl   = $waitResult.DataverseUrl
        EnvironmentId  = $createResult.EnvironmentId
        FriendlyName   = $createResult.EnvironmentName
        ElapsedMinutes = $waitResult.ElapsedMinutes
        OperationUrl   = $createResult.OperationUrl
    }
}

Export-ModuleMember -Function @(
    'Install-PPAdminModule',
    'Connect-PPAdmin',
    'Get-PPEnvironmentLocations',
    'New-UDEEnvironment',
    'Wait-UDEEnvironment',
    'Invoke-PPEnvironmentProvisioning'
)

#Requires -Version 5.1
<#
.SYNOPSIS
    Interactive user input collection and validation for UnifiedDevBootstrap.
.DESCRIPTION
    Prompts for any required values not supplied via CLI parameters.
    Validates all inputs before returning a resolved hashtable.
#>

function Get-UserInputs {
    <#
    .SYNOPSIS
        Collects and validates all user inputs, prompting interactively for any not supplied via CLI.
    .PARAMETER BoundParameters
        The $PSBoundParameters from the main script's param() block.
    .PARAMETER Defaults
        The loaded defaults.json configuration object.
    .OUTPUTS
        Hashtable of all resolved input values.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [hashtable]$BoundParameters,

        [Parameter(Mandatory)]
        [PSObject]$Defaults
    )

    $inputs = @{}

    # --- Environment Mode: Existing or CreateNew ---
    $inputs.EnvironmentMode = Resolve-ChoiceInput `
        -BoundParameters $BoundParameters `
        -ParamName 'EnvironmentMode' `
        -PromptText $Defaults.userPrompts.environmentMode.prompt `
        -Choices $Defaults.userPrompts.environmentMode.choices `
        -DefaultValue $Defaults.userPrompts.environmentMode.default

    if ($inputs.EnvironmentMode -eq 'CreateNew') {
        # --- Collect new environment parameters ---

        # Template (maps to a template ID in config)
        $templateFriendly = Resolve-ChoiceInput `
            -BoundParameters $BoundParameters `
            -ParamName 'PPTemplate' `
            -PromptText $Defaults.userPrompts.ppTemplate.prompt `
            -Choices $Defaults.userPrompts.ppTemplate.choices `
            -DefaultValue $Defaults.userPrompts.ppTemplate.default

        # Map friendly name to template ID
        $templateMap = @{}
        foreach ($prop in $Defaults.powerPlatformEnvironment.templateMap.PSObject.Properties) {
            $templateMap[$prop.Name] = $prop.Value
        }
        if ($templateMap.ContainsKey($templateFriendly)) {
            $inputs.PPTemplate = $templateMap[$templateFriendly]
        }
        else {
            $inputs.PPTemplate = $templateFriendly  # Allow raw template ID via CLI
        }
        $inputs.PPTemplateFriendly = $templateFriendly

        # Display Name (validated <= 18 chars)
        $maxLen = $Defaults.powerPlatformEnvironment.displayNameMaxLength
        $inputs.PPDisplayName = Resolve-Input `
            -BoundParameters $BoundParameters `
            -ParamName 'PPDisplayName' `
            -PromptText $Defaults.userPrompts.ppDisplayName.prompt `
            -DefaultValue $Defaults.userPrompts.ppDisplayName.default `
            -Required $true `
            -ValidationPattern "^.{1,$maxLen}$" `
            -ValidationMessage "Display name must be 1-$maxLen characters"

        # Location (geographic)
        $inputs.PPLocation = Resolve-Input `
            -BoundParameters $BoundParameters `
            -ParamName 'PPLocation' `
            -PromptText $Defaults.userPrompts.ppLocation.prompt `
            -DefaultValue $Defaults.userPrompts.ppLocation.default `
            -Required $true

        # Region (Azure region within location — optional)
        $inputs.PPRegion = Resolve-Input `
            -BoundParameters $BoundParameters `
            -ParamName 'PPRegion' `
            -PromptText $Defaults.userPrompts.ppRegion.prompt `
            -DefaultValue $Defaults.userPrompts.ppRegion.default `
            -Required $false

        # Environment SKU is always Sandbox for new environments
        $inputs.PPEnvironmentSku = 'Sandbox'

        # Demo Data
        $inputs.PPDemoData = Resolve-ChoiceInput `
            -BoundParameters $BoundParameters `
            -ParamName 'PPDemoData' `
            -PromptText $Defaults.userPrompts.ppDemoData.prompt `
            -Choices $Defaults.userPrompts.ppDemoData.choices `
            -DefaultValue $Defaults.userPrompts.ppDemoData.default

        # Timeout
        $inputs.PPTimeoutMinutes = Resolve-Input `
            -BoundParameters $BoundParameters `
            -ParamName 'PPTimeoutMinutes' `
            -PromptText $Defaults.userPrompts.ppTimeoutMinutes.prompt `
            -DefaultValue $Defaults.userPrompts.ppTimeoutMinutes.default `
            -Required $false `
            -ValidationPattern $Defaults.userPrompts.ppTimeoutMinutes.validation `
            -ValidationMessage $Defaults.userPrompts.ppTimeoutMinutes.validationMessage

        $inputs.PPTimeoutMinutes = [int]$inputs.PPTimeoutMinutes

        # DataverseUrl will be populated after provisioning in Phase 1
        $inputs.DataverseUrl = $null

        Write-Log -Level INFO -Message "Will create new environment: $($inputs.PPDisplayName) ($($inputs.PPTemplateFriendly))"
    }
    else {
        # --- Existing environment: collect Dataverse URL as before ---
        $inputs.DataverseUrl = Resolve-Input `
            -BoundParameters $BoundParameters `
            -ParamName 'DataverseUrl' `
            -PromptText $Defaults.userPrompts.dataverseUrl.prompt `
            -DefaultValue $Defaults.userPrompts.dataverseUrl.default `
            -Required $true `
            -ValidationPattern $Defaults.userPrompts.dataverseUrl.validation `
            -ValidationMessage 'URL must match https://<org>.crm.dynamics.com format'

        # Normalize: ensure trailing slash
        if ($inputs.DataverseUrl -and -not $inputs.DataverseUrl.EndsWith('/')) {
            $inputs.DataverseUrl += '/'
        }
    }

    # --- Auth Method ---
    $inputs.AuthMethod = Resolve-ChoiceInput `
        -BoundParameters $BoundParameters `
        -ParamName 'AuthMethod' `
        -PromptText $Defaults.userPrompts.authMethod.prompt `
        -Choices $Defaults.userPrompts.authMethod.choices `
        -DefaultValue $Defaults.userPrompts.authMethod.default

    # --- Service Principal params (only if AuthMethod = ServicePrincipal) ---
    if ($inputs.AuthMethod -eq 'ServicePrincipal') {
        $inputs.AppId = Resolve-Input `
            -BoundParameters $BoundParameters `
            -ParamName 'AppId' `
            -PromptText 'Application (Client) ID for service principal' `
            -DefaultValue '' `
            -Required $true `
            -ValidationPattern '^[0-9a-fA-F\-]{36}$' `
            -ValidationMessage 'Must be a valid GUID (e.g. 00000000-0000-0000-0000-000000000000)'

        $inputs.ClientSecret = Resolve-SecureInput `
            -BoundParameters $BoundParameters `
            -ParamName 'ClientSecret' `
            -PromptText 'Client Secret for service principal'

        $inputs.TenantId = Resolve-Input `
            -BoundParameters $BoundParameters `
            -ParamName 'TenantId' `
            -PromptText 'Azure AD Tenant ID' `
            -DefaultValue '' `
            -Required $true `
            -ValidationPattern '^[0-9a-fA-F\-]{36}$' `
            -ValidationMessage 'Must be a valid GUID'
    }

    # --- VS Edition ---
    $inputs.VSEdition = Resolve-ChoiceInput `
        -BoundParameters $BoundParameters `
        -ParamName 'VSEdition' `
        -PromptText $Defaults.userPrompts.vsEdition.prompt `
        -Choices $Defaults.userPrompts.vsEdition.choices `
        -DefaultValue $Defaults.userPrompts.vsEdition.default

    # --- VS Install Path ---
    $defaultVSPath = "C:\Program Files\Microsoft Visual Studio\2022\$($inputs.VSEdition)"
    $inputs.VSInstallPath = Resolve-Input `
        -BoundParameters $BoundParameters `
        -ParamName 'VSInstallPath' `
        -PromptText "Visual Studio install path" `
        -DefaultValue $defaultVSPath `
        -Required $false

    # --- Install DGML ---
    $inputs.InstallDGML = Resolve-ChoiceInput `
        -BoundParameters $BoundParameters `
        -ParamName 'InstallDGML' `
        -PromptText $Defaults.userPrompts.installDGML.prompt `
        -Choices $Defaults.userPrompts.installDGML.choices `
        -DefaultValue $Defaults.userPrompts.installDGML.default

    # --- Custom Metadata Path ---
    $inputs.CustomMetadataPath = Resolve-Input `
        -BoundParameters $BoundParameters `
        -ParamName 'CustomMetadataPath' `
        -PromptText $Defaults.userPrompts.customMetadataPath.prompt `
        -DefaultValue $Defaults.userPrompts.customMetadataPath.default `
        -Required $false

    # --- Cross-Ref DB Server ---
    $inputs.CrossRefDBServer = Resolve-Input `
        -BoundParameters $BoundParameters `
        -ParamName 'CrossRefDBServer' `
        -PromptText $Defaults.userPrompts.crossRefDBServer.prompt `
        -DefaultValue $Defaults.userPrompts.crossRefDBServer.default `
        -Required $false

    # --- Install 7-Zip ---
    $inputs.InstallSevenZip = Resolve-ChoiceInput `
        -BoundParameters $BoundParameters `
        -ParamName 'InstallSevenZip' `
        -PromptText $Defaults.userPrompts.installSevenZip.prompt `
        -Choices $Defaults.userPrompts.installSevenZip.choices `
        -DefaultValue $Defaults.userPrompts.installSevenZip.default

    # --- Proxy Server ---
    $inputs.ProxyServer = Resolve-Input `
        -BoundParameters $BoundParameters `
        -ParamName 'ProxyServer' `
        -PromptText $Defaults.userPrompts.proxyServer.prompt `
        -DefaultValue $Defaults.userPrompts.proxyServer.default `
        -Required $false

    # --- SkipOptionalComponents flag ---
    if ($BoundParameters.ContainsKey('SkipOptionalComponents') -and $BoundParameters['SkipOptionalComponents']) {
        $inputs.InstallDGML = 'No'
        $inputs.InstallSevenZip = 'No'
    }

    # Log resolved inputs
    Write-Log -Level INFO -Message 'Resolved user inputs:'
    foreach ($key in ($inputs.Keys | Sort-Object)) {
        $val = $inputs[$key]
        if ($key -match 'Secret|Password|Token') {
            $val = '********'
        }
        Write-Log -Level DEBUG -Message "  $key = $val"
    }

    return $inputs
}

function Resolve-Input {
    <#
    .SYNOPSIS
        Resolves a single input: uses CLI param if provided, else prompts interactively.
    #>
    [CmdletBinding()]
    param(
        [hashtable]$BoundParameters,
        [string]$ParamName,
        [string]$PromptText,
        [string]$DefaultValue,
        [bool]$Required = $false,
        [string]$ValidationPattern,
        [string]$ValidationMessage
    )

    # Check if supplied via CLI
    if ($BoundParameters.ContainsKey($ParamName) -and -not [string]::IsNullOrWhiteSpace($BoundParameters[$ParamName])) {
        $value = $BoundParameters[$ParamName]
    }
    else {
        # Interactive prompt
        $value = Read-InputWithDefault -Prompt $PromptText -Default $DefaultValue
    }

    # Validation loop
    while ($true) {
        if ($Required -and [string]::IsNullOrWhiteSpace($value)) {
            Write-Host '  This value is required. Please enter a value.' -ForegroundColor Yellow
            $value = Read-InputWithDefault -Prompt $PromptText -Default $DefaultValue
            continue
        }

        if ($ValidationPattern -and -not [string]::IsNullOrWhiteSpace($value)) {
            if ($value -notmatch $ValidationPattern) {
                Write-Host "  Invalid input: $ValidationMessage" -ForegroundColor Yellow
                $value = Read-InputWithDefault -Prompt $PromptText -Default $DefaultValue
                continue
            }
        }

        break
    }

    # Apply default if blank and not required
    if ([string]::IsNullOrWhiteSpace($value) -and -not [string]::IsNullOrWhiteSpace($DefaultValue)) {
        $value = $DefaultValue
    }

    return $value
}

function Resolve-ChoiceInput {
    <#
    .SYNOPSIS
        Resolves a choice-based input (numbered menu).
    #>
    [CmdletBinding()]
    param(
        [hashtable]$BoundParameters,
        [string]$ParamName,
        [string]$PromptText,
        [string[]]$Choices,
        [string]$DefaultValue
    )

    # Check if supplied via CLI
    if ($BoundParameters.ContainsKey($ParamName) -and -not [string]::IsNullOrWhiteSpace($BoundParameters[$ParamName])) {
        $supplied = $BoundParameters[$ParamName]
        # Validate it's a valid choice
        if ($Choices -contains $supplied) {
            return $supplied
        }
        Write-Host "  Invalid value '$supplied' for $ParamName. Valid choices: $($Choices -join ', ')" -ForegroundColor Yellow
    }

    # Interactive numbered menu
    Write-Host ''
    Write-Host "  $PromptText" -ForegroundColor White
    $defaultIndex = 0
    for ($i = 0; $i -lt $Choices.Count; $i++) {
        $marker = ''
        if ($Choices[$i] -eq $DefaultValue) {
            $marker = ' (default)'
            $defaultIndex = $i
        }
        Write-Host "    [$($i + 1)] $($Choices[$i])$marker" -ForegroundColor Gray
    }

    while ($true) {
        $raw = Read-Host "  Enter choice [1-$($Choices.Count)] (default: $($defaultIndex + 1))"
        if ([string]::IsNullOrWhiteSpace($raw)) {
            return $DefaultValue
        }

        $num = 0
        if ([int]::TryParse($raw, [ref]$num) -and $num -ge 1 -and $num -le $Choices.Count) {
            return $Choices[$num - 1]
        }

        # Also accept the choice text directly
        if ($Choices -contains $raw) {
            return $raw
        }

        Write-Host "  Invalid choice. Enter a number 1-$($Choices.Count)." -ForegroundColor Yellow
    }
}

function Resolve-SecureInput {
    <#
    .SYNOPSIS
        Resolves a sensitive input (masked on screen).
    #>
    [CmdletBinding()]
    param(
        [hashtable]$BoundParameters,
        [string]$ParamName,
        [string]$PromptText
    )

    if ($BoundParameters.ContainsKey($ParamName) -and -not [string]::IsNullOrWhiteSpace($BoundParameters[$ParamName])) {
        $value = $BoundParameters[$ParamName]
        # Register as secret for log masking
        Register-Secret -Value $value
        return $value
    }

    $secure = Read-Host -Prompt "  $PromptText" -AsSecureString
    $bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    $value = [System.Runtime.InteropServices.Marshal]::PtrToStringAuto($bstr)
    [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)

    if (-not [string]::IsNullOrWhiteSpace($value)) {
        Register-Secret -Value $value
    }

    return $value
}

function Read-InputWithDefault {
    <#
    .SYNOPSIS
        Reads a line from the user with a displayed default value.
    #>
    [CmdletBinding()]
    param(
        [string]$Prompt,
        [string]$Default
    )

    $displayDefault = if ([string]::IsNullOrWhiteSpace($Default)) { '' } else { " [$Default]" }
    $raw = Read-Host "  $Prompt$displayDefault"

    if ([string]::IsNullOrWhiteSpace($raw)) {
        return $Default
    }
    return $raw
}

Export-ModuleMember -Function @(
    'Get-UserInputs'
)

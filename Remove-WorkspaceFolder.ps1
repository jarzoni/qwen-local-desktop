[CmdletBinding(DefaultParameterSetName = 'Interactive')]
param(
    [Parameter(ParameterSetName = 'ByPath', Position = 0)]
    [string]$Path,

    [Parameter(ParameterSetName = 'ByNumber')]
    [ValidateRange(1, [int]::MaxValue)]
    [int]$Number
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$configPath = Join-Path $projectRoot 'config\workspace-folders.json'

function Write-Utf8NoBom {
    param(
        [Parameter(Mandatory)]
        [string]$LiteralPath,

        [Parameter(Mandatory)]
        [string]$Value
    )

    $encoding = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($LiteralPath, $Value, $encoding)
}

if (-not (Test-Path -LiteralPath $configPath)) {
    Write-Host 'No folders are shared with Qwen.'
    exit 0
}

$settings = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
$folders = @($settings.folders | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_) })

if ($folders.Count -eq 0) {
    Write-Host 'No folders are shared with Qwen.'
    exit 0
}

if ($PSCmdlet.ParameterSetName -eq 'Interactive') {
    for ($index = 0; $index -lt $folders.Count; $index++) {
        Write-Host ('{0}. {1}' -f ($index + 1), $folders[$index])
    }

    $selection = Read-Host 'Enter the number to stop sharing (the folder itself will not be deleted)'
    $parsedNumber = 0
    if (-not [int]::TryParse($selection, [ref]$parsedNumber)) {
        throw 'Enter a valid folder number.'
    }
    $Number = $parsedNumber
}

if ($PSCmdlet.ParameterSetName -eq 'ByPath') {
    $candidate = [System.IO.Path]::GetFullPath($Path).TrimEnd('\')
    $targetIndex = -1
    for ($index = 0; $index -lt $folders.Count; $index++) {
        $saved = [System.IO.Path]::GetFullPath([string]$folders[$index]).TrimEnd('\')
        if ([string]::Equals($saved, $candidate, [System.StringComparison]::OrdinalIgnoreCase)) {
            $targetIndex = $index
            break
        }
    }
} else {
    $targetIndex = $Number - 1
}

if ($targetIndex -lt 0 -or $targetIndex -ge $folders.Count) {
    throw 'That folder is not in the shared-folder list.'
}

$removed = [string]$folders[$targetIndex]
$remaining = @()
for ($index = 0; $index -lt $folders.Count; $index++) {
    if ($index -ne $targetIndex) {
        $remaining += [string]$folders[$index]
    }
}

$json = [ordered]@{ folders = @($remaining) } | ConvertTo-Json -Depth 3
Write-Utf8NoBom -LiteralPath $configPath -Value ($json + [Environment]::NewLine)

Write-Host "No longer shared with Qwen: $removed"
Write-Host 'Nothing in the folder was deleted. Restart Qwen for the change to take effect.'

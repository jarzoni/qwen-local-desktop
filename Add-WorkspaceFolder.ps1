[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$Path
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$configDirectory = Join-Path $projectRoot 'config'
$configPath = Join-Path $configDirectory 'workspace-folders.json'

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

if ([string]::IsNullOrWhiteSpace($Path)) {
    Add-Type -AssemblyName System.Windows.Forms
    $picker = New-Object System.Windows.Forms.FolderBrowserDialog
    $picker.Description = 'Choose a folder Qwen may read and edit'
    $picker.ShowNewFolderButton = $true

    if ($picker.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) {
        Write-Host 'No folder was added.'
        exit 0
    }

    $Path = $picker.SelectedPath
}

if (-not (Test-Path -LiteralPath $Path -PathType Container)) {
    throw "Folder does not exist: $Path"
}

$resolvedPath = (Resolve-Path -LiteralPath $Path).ProviderPath
$resolvedPath = [System.IO.Path]::GetFullPath($resolvedPath)
$driveRoot = [System.IO.Path]::GetPathRoot($resolvedPath)

if ($resolvedPath.TrimEnd('\') -eq $driveRoot.TrimEnd('\')) {
    throw 'For safety, an entire drive cannot be shared. Choose a specific folder instead.'
}

$folders = @()
if (Test-Path -LiteralPath $configPath) {
    $settings = Get-Content -LiteralPath $configPath -Raw | ConvertFrom-Json
    $folders = @($settings.folders | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_) })
}

$alreadyAdded = $folders | Where-Object {
    [string]::Equals(
        [System.IO.Path]::GetFullPath([string]$_).TrimEnd('\'),
        $resolvedPath.TrimEnd('\'),
        [System.StringComparison]::OrdinalIgnoreCase
    )
}

if ($alreadyAdded) {
    Write-Host "Already shared with Qwen: $resolvedPath"
    exit 0
}

New-Item -ItemType Directory -Force -Path $configDirectory | Out-Null
$folders += $resolvedPath
$json = [ordered]@{ folders = @($folders) } | ConvertTo-Json -Depth 3
Write-Utf8NoBom -LiteralPath $configPath -Value ($json + [Environment]::NewLine)

Write-Host "Added: $resolvedPath"
Write-Host 'Restart Qwen for the new folder access to take effect.'
Write-Warning 'Qwen can now create, overwrite, rename, and edit files inside this folder. Keep backups or use Git for important work.'

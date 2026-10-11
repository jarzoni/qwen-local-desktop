[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$configPath = Join-Path $projectRoot 'config\workspace-folders.json'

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

for ($index = 0; $index -lt $folders.Count; $index++) {
    [pscustomobject]@{
        Number = $index + 1
        Folder = [string]$folders[$index]
        Exists = Test-Path -LiteralPath ([string]$folders[$index]) -PathType Container
    }
}

[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$projectRoot = [System.IO.Path]::GetFullPath((Split-Path -Parent $MyInvocation.MyCommand.Path))
$stopped = 0

Get-Process -Name 'llama-server' -ErrorAction SilentlyContinue |
    Where-Object {
        $_.Path -and
        [System.IO.Path]::GetFullPath($_.Path).StartsWith(
            $projectRoot + [System.IO.Path]::DirectorySeparatorChar,
            [System.StringComparison]::OrdinalIgnoreCase
        )
    } |
    ForEach-Object {
        Stop-Process -Id $_.Id -Force
        $stopped++
    }

if ($stopped -eq 0) {
    Write-Host 'The project-local Qwen server was not running.'
} else {
    Write-Host "Stopped $stopped project-local Qwen server process(es)."
}

[CmdletBinding()]
param(
    [ValidateRange(4096, 32768)]
    [int]$ContextSize = 8192,

    [ValidateSet('on', 'off', 'auto')]
    [string]$Reasoning = 'auto'
)

$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$server = Join-Path $projectRoot 'runtime\llama-server.exe'
$model = Join-Path $projectRoot 'models\Qwen3.5-9B-Q4_K_M.gguf'
$logFile = Join-Path $projectRoot 'logs\server.log'
$folderConfig = Join-Path $projectRoot 'config\workspace-folders.json'
$generatedMcpConfig = Join-Path $projectRoot 'config\mcp-servers.generated.json'
$filesystemServer = Join-Path $projectRoot 'mcp-filesystem\node_modules\@modelcontextprotocol\server-filesystem\dist\index.js'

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

if (-not (Test-Path -LiteralPath $server)) {
    throw "Missing llama.cpp server: $server"
}

if (-not (Test-Path -LiteralPath $model)) {
    throw "Missing Qwen model: $model"
}

$workspaceFolders = @()
if (Test-Path -LiteralPath $folderConfig) {
    $settings = Get-Content -LiteralPath $folderConfig -Raw | ConvertFrom-Json
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

    foreach ($configuredFolder in @($settings.folders)) {
        if ([string]::IsNullOrWhiteSpace([string]$configuredFolder)) {
            continue
        }

        if (-not (Test-Path -LiteralPath ([string]$configuredFolder) -PathType Container)) {
            Write-Warning "Skipping missing shared folder: $configuredFolder"
            continue
        }

        $resolvedFolder = [System.IO.Path]::GetFullPath((Resolve-Path -LiteralPath ([string]$configuredFolder)).ProviderPath)
        if ($seen.Add($resolvedFolder)) {
            $workspaceFolders += $resolvedFolder
        }
    }
}

$serverArguments = @(
    '--model', $model,
    '--alias', 'qwen3.5-9b',
    '--host', '127.0.0.1',
    '--port', '8080',
    '--ctx-size', [string]$ContextSize,
    '--parallel', '1',
    '--gpu-layers', 'auto',
    '--fit', 'on',
    '--fit-target', '768',
    '--flash-attn', 'on',
    '--cache-type-k', 'q8_0',
    '--cache-type-v', 'q8_0',
    '--threads', '12',
    '--threads-batch', '20',
    '--jinja',
    '--reasoning', $Reasoning,
    '--cors-origins', 'http://127.0.0.1:8080,http://localhost:8080',
    '--webui',
    '--log-file', $logFile
)

if ($workspaceFolders.Count -gt 0) {
    if (-not (Test-Path -LiteralPath $filesystemServer -PathType Leaf)) {
        throw "Missing filesystem tool server: $filesystemServer"
    }

    $nodeCommand = Get-Command node.exe -ErrorAction SilentlyContinue
    if (-not $nodeCommand) {
        throw 'Node.js is required for the restricted filesystem tools but was not found.'
    }

    $mcpConfig = [ordered]@{
        mcpServers = [ordered]@{
            workspace = [ordered]@{
                command = $nodeCommand.Source
                args = @($filesystemServer) + @($workspaceFolders)
                cwd = $projectRoot
                timeout_ms = 30000
            }
        }
    }
    $mcpJson = $mcpConfig | ConvertTo-Json -Depth 6
    Write-Utf8NoBom -LiteralPath $generatedMcpConfig -Value ($mcpJson + [Environment]::NewLine)
    $serverArguments += @('--mcp-servers-config', $generatedMcpConfig)

    Write-Host 'Folder editing is enabled only for:'
    $workspaceFolders | ForEach-Object { Write-Host "  $_" }
} else {
    if (Test-Path -LiteralPath $generatedMcpConfig) {
        Remove-Item -LiteralPath $generatedMcpConfig -Force
    }
    Write-Host 'Folder editing is off. Run Add-WorkspaceFolder.cmd to share a folder.'
}

Write-Host 'Starting Qwen3.5-9B at http://127.0.0.1:8080'
Write-Host 'Chat UI: http://127.0.0.1:8080'
Write-Host 'OpenAI-compatible API: http://127.0.0.1:8080/v1'
Write-Host 'Press Ctrl+C to stop.'

& $server @serverArguments

exit $LASTEXITCODE

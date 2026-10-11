# Qwen3.5-9B Q4_K_M local runtime

This project contains a self-contained Windows deployment of Qwen3.5-9B using
the CUDA-enabled `llama.cpp` runtime. It does not use Ollama and listens only on
the local loopback interface.

## Recommended: desktop app

Double-click `Qwen Desktop.exe`. The app starts the local model invisibly,
displays the same llama.cpp chat interface in its window, and stops the model
when the window closes.

Use **Add folder** or **Manage folders** in the top-right corner to control the
folders Qwen may edit. The app applies changes and restarts the model
automatically; the PowerShell helper scripts are not needed for normal use.

File paths shown in backticks in the conversation are clickable. Left-click,
right-click, or press Enter on a path to open Windows Explorer with the file
selected. For safety, the app resolves and opens only files inside folders that
you explicitly shared with Qwen.

The **Context** selector offers 8K through 300K. The selected default is
**300K experimental** (307,200 tokens). Contexts above the model's native 256K
limit use YaRN scaling. Choose a smaller profile if another GPU-heavy program
causes memory pressure; changing the selection restarts Qwen automatically.

Visible reasoning is disabled. Qwen may use up to 1,024 hidden reasoning tokens
for accuracy; they are neither displayed nor retained in future conversation
context. Qwen is instructed to return only the final, concise answer unless an
explanation is explicitly requested. For Finnish math and number-conversion
questions, the default response is only `3. Yhteenveto` with the final equation
and `Vastaus:` line. The UI output ceiling is 4,096 tokens so file-editing tool
calls still have enough room; normal answers remain short.
The default sampling temperature is 0.2 for more consistent arithmetic.

## Manual start (advanced/fallback)

Double-click `Start-Qwen.cmd`, or run:

```powershell
.\Start-Qwen.ps1
```

Then open <http://127.0.0.1:8080> for the built-in chat interface. The
OpenAI-compatible API base URL is `http://127.0.0.1:8080/v1`, and the model ID
is `qwen3.5-9b`.

Use `-Reasoning off` for concise answers or `-Reasoning on` for difficult math
and algorithm work:

```powershell
.\Start-Qwen.ps1 -Reasoning on
```

## Give Qwen access to a folder manually

1. Double-click `Add-WorkspaceFolder.cmd` and choose a folder. You can also drag
   a folder onto the `.cmd` file or run:

   ```powershell
   .\Add-WorkspaceFolder.ps1 -Path 'D:\path\to\your-project'
   ```

2. Restart Qwen with `Start-Qwen.cmd`.
3. In chat, ask Qwen to inspect or edit a file in the shared folder. The
   available tools appear with names beginning with `workspace_`.

Only folders listed by `List-WorkspaceFolders.ps1` are passed to the filesystem
tool server. Qwen has no shell tool and cannot use these tools to access paths
outside those folder roots. The tools can create directories and can read,
create, overwrite, edit, move, or rename files inside shared folders.

To revoke a folder, double-click `Remove-WorkspaceFolder.cmd` or run:

```powershell
.\Remove-WorkspaceFolder.ps1 -Path 'D:\path\to\your-project'
```

Revoking access does not delete the folder or any of its contents. Restart Qwen
after changing the shared-folder list.

> Folder edits are real. Keep important folders backed up or under version
> control, phrase edit requests narrowly, and review the resulting changes.

## Stop and test

Press `Ctrl+C` in the server window, or run `Stop-Qwen.ps1`. While the server is
running, `Test-Qwen.ps1` verifies its health and model metadata.

## Installed components

- Model: `lmstudio-community/Qwen3.5-9B-GGUF`, revision
  `1379f25c6b505a3fc737bd7818cb09389cf807c1`
- File: `Qwen3.5-9B-Q4_K_M.gguf`
- SHA-256: `cd76ec205963b3b33350093e6904d9de16c4e666fd104e1f632d25c7f15f2a13`
- Runtime: `llama.cpp` build `b11552`, CUDA 12.4 Windows x64
- Filesystem tools: `@modelcontextprotocol/server-filesystem` 1.0.0
- Default context: 8192 tokens
- Network binding: `127.0.0.1:8080`

The runtime automatically fits GPU layers while preserving roughly 768 MiB of
free VRAM. The Q8 KV cache and single server slot keep memory use predictable on
an 8 GB RTX 3070 Ti.

## Repository scope

This repository contains the desktop wrapper, helper scripts, and dependency
manifests. The multi-gigabyte model, CUDA/llama.cpp runtime, generated settings,
logs, browser profile, and compiled executables are intentionally excluded.
